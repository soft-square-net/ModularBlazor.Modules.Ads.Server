using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using ModularBlazor.Modules.Ads.Server.Core.Settings;
using ModularBlazor.Modules.Ads.Server.UseCases;
using ModularBlazor.Modules.Ads.Server.UseCases.Gam;

namespace ModularBlazor.Modules.Ads.Server.Infrastructure.Gam;

/// <summary>
/// <see cref="IGamPricingRules"/> over the Ad Manager REST API (v1, Beta): <c>networks.pricingRules</c> (list, create,
/// patch, batchActivate, batchDeactivate), <c>networks.geoTargets</c> and <c>networks.deviceCategories</c>.
/// A rule's targeting is <c>geoTargeting.{targetedGeos,excludedGeos}</c> and
/// <c>technologyTargeting.deviceCategoryTargeting.targetedCategories</c>; each floor is a FLOOR subrule with
/// <c>cpmThreshold</c> (google.type.Money, USD) and a creative format / size selector.
/// </summary>
public sealed class GamRestPricingRules(HttpClient http, GoogleServiceAccount account, IOptions<AdsOptions> options) : IGamPricingRules
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private Uri Url(string path) => new(new Uri(EnsureSlash(options.Value.Gam.BaseUrl)), path);

    private static string EnsureSlash(string url) => url.EndsWith('/') ? url : url + "/";

    public async Task<IReadOnlyList<GamRule>> ListAsync(string network, string prefix, CancellationToken ct)
    {
        var filter = $"displayName = \"{prefix.Replace("\"", "")}*\"";
        var rules = new List<GamRule>();
        await foreach (var item in PagesAsync($"networks/{network}/pricingRules", "pricingRules", filter, ct))
        {
            var rule = ParseRule(item);
            if (rule.Spec.DisplayName.StartsWith(prefix, StringComparison.Ordinal)) rules.Add(rule);
        }
        return rules;
    }

    public async Task<IReadOnlyDictionary<string, string>> CountriesAsync(string network, IReadOnlyCollection<string> isoCodes, CancellationToken ct)
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var code in isoCodes)
        {
            var candidates = new List<JsonNode>();
            await foreach (var geo in PagesAsync($"networks/{network}/geoTargets", "geoTargets", $"regionCode = \"{code}\"", ct)) candidates.Add(geo);
            // The country itself, not a region or city with the same region code: type Country, else the one without parents.
            var country = candidates.FirstOrDefault(g => string.Equals((string?)g["type"], "COUNTRY", StringComparison.OrdinalIgnoreCase))
                ?? candidates.OrderBy(g => (g["parentNames"] as JsonArray)?.Count ?? 0).FirstOrDefault();
            if ((string?)country?["name"] is { Length: > 0 } name) found[code] = name;
        }
        return found;
    }

    public async Task<IReadOnlyDictionary<string, string>> DeviceCategoriesAsync(string network, CancellationToken ct)
    {
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        await foreach (var item in PagesAsync($"networks/{network}/deviceCategories", "deviceCategories", null, ct))
            if ((string?)item["displayName"] is { } display && (string?)item["name"] is { } name) found[display] = name;
        return found;
    }

    public async Task<string> CreateAsync(string network, GamRuleSpec spec, CancellationToken ct)
    {
        var created = await SendAsync(HttpMethod.Post, $"networks/{network}/pricingRules", Body(spec), ct);
        return (string?)created?["name"] ?? throw new GamException($"GAM created rule '{spec.DisplayName}' but sent no name.");
    }

    public async Task UpdateAsync(string name, GamRuleSpec spec, CancellationToken ct) =>
        await SendAsync(HttpMethod.Patch, $"{name}?updateMask=displayName,targeting,pricingSubrules", Body(spec), ct);

    public async Task ActivateAsync(string network, IReadOnlyList<string> names, CancellationToken ct) =>
        await SendAsync(HttpMethod.Post, $"networks/{network}/pricingRules:batchActivate", new JsonObject { ["names"] = new JsonArray([.. names.Select(n => JsonValue.Create(n))]) }, ct);

    public async Task DeactivateAsync(string network, IReadOnlyList<string> names, CancellationToken ct) =>
        await SendAsync(HttpMethod.Post, $"networks/{network}/pricingRules:batchDeactivate", new JsonObject { ["names"] = new JsonArray([.. names.Select(n => JsonValue.Create(n))]) }, ct);

    /// <summary>The request body of a rule.</summary>
    public static JsonObject Body(GamRuleSpec spec)
    {
        var targeting = new JsonObject();
        if (spec.TargetedGeos.Count > 0 || spec.ExcludedGeos.Count > 0)
        {
            var geo = new JsonObject();
            if (spec.TargetedGeos.Count > 0) geo["targetedGeos"] = Strings(spec.TargetedGeos);
            if (spec.ExcludedGeos.Count > 0) geo["excludedGeos"] = Strings(spec.ExcludedGeos);
            targeting["geoTargeting"] = geo;
        }
        if (spec.DeviceCategory is { } device)
            targeting["technologyTargeting"] = new JsonObject
            {
                ["deviceCategoryTargeting"] = new JsonObject { ["targetedCategories"] = Strings([device]) }
            };
        var subrules = new JsonArray();
        foreach (var floor in spec.Floors)
        {
            var selector = new JsonObject { ["creativeFormatSelector"] = new JsonObject { ["creativeFormat"] = floor.Format } };
            if (floor.Size is { } size)
                selector["sizeSelector"] = new JsonObject
                {
                    ["sizes"] = new JsonArray(new JsonObject { ["width"] = size.Width, ["height"] = size.Height, ["sizeType"] = "PIXEL" }),
                    ["targeted"] = true
                };
            subrules.Add(new JsonObject
            {
                ["cpmThresholdType"] = "FLOOR",
                ["cpmThreshold"] = Money(floor.CpmUsd),
                ["candidateSelector"] = selector
            });
        }
        return new JsonObject { ["displayName"] = spec.DisplayName, ["targeting"] = targeting, ["pricingSubrules"] = subrules };
    }

    /// <summary>google.type.Money: whole units as a string, the fraction in nanos.</summary>
    public static JsonObject Money(decimal usd)
    {
        var units = decimal.Truncate(usd);
        return new JsonObject
        {
            ["currencyCode"] = "USD",
            ["units"] = units.ToString(CultureInfo.InvariantCulture),
            ["nanos"] = (int)decimal.Round((usd - units) * 1_000_000_000m)
        };
    }

    public static GamRule ParseRule(JsonNode item)
    {
        var targeting = item["targeting"];
        var floors = new List<GamFloor>();
        foreach (var sub in item["pricingSubrules"] as JsonArray ?? [])
        {
            if (sub is null || (string?)sub["cpmThresholdType"] is { } type && type != "FLOOR") continue;
            var money = sub["cpmThreshold"];
            var units = decimal.TryParse((string?)money?["units"] ?? money?["units"]?.ToString() ?? "0", NumberStyles.Integer, CultureInfo.InvariantCulture, out var u) ? u : 0;
            var nanos = money?["nanos"] is { } n ? n.GetValue<int>() : 0;
            var selector = sub["candidateSelector"];
            var format = (string?)selector?["creativeFormatSelector"]?["creativeFormat"] ?? "DISPLAY";
            var size = selector?["sizeSelector"]?["sizes"]?[0] is { } s
                ? new AdSize(s["width"]!.GetValue<int>(), s["height"]!.GetValue<int>())
                : null;
            floors.Add(new GamFloor(format, size, decimal.Round(units + nanos / 1_000_000_000m, 2)));
        }
        var spec = new GamRuleSpec(
            (string?)item["displayName"] ?? "",
            Read(targeting?["geoTargeting"]?["targetedGeos"]),
            Read(targeting?["geoTargeting"]?["excludedGeos"]),
            Read(targeting?["technologyTargeting"]?["deviceCategoryTargeting"]?["targetedCategories"]).FirstOrDefault(),
            floors);
        return new GamRule((string?)item["name"] ?? "", (string?)item["status"] ?? "RULE_STATUS_UNSPECIFIED", spec);
    }

    private static List<string> Read(JsonNode? array) =>
        (array as JsonArray)?.Select(v => (string?)v).Where(v => v is not null).Select(v => v!).Order().ToList() ?? [];

    private static JsonArray Strings(IEnumerable<string> values) => new([.. values.Select(v => JsonValue.Create(v))]);

    private async IAsyncEnumerable<JsonNode> PagesAsync(string path, string field, string? filter,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        string? token = null;
        var pages = 0;
        do
        {
            var query = new List<string> { "pageSize=1000" };
            if (filter is not null) query.Add("filter=" + Uri.EscapeDataString(filter));
            if (token is not null) query.Add("pageToken=" + Uri.EscapeDataString(token));
            var page = await SendAsync(HttpMethod.Get, $"{path}?{string.Join('&', query)}", null, ct);
            foreach (var item in page?[field] as JsonArray ?? []) if (item is not null) yield return item;
            token = (string?)page?["nextPageToken"] is { Length: > 0 } next ? next : null;
        } while (token is not null && ++pages < 50);
    }

    private async Task<JsonNode?> SendAsync(HttpMethod method, string path, JsonNode? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, Url(path));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await account.TokenAsync(http, ct));
        if (body is not null) request.Content = JsonContent.Create(body, options: Json);
        using var response = await http.SendAsync(request, ct);
        var text = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            var message = TryMessage(text);
            throw new GamException($"GAM answered {(int)response.StatusCode} to {method} {path.Split('?')[0]}{(message is null ? "" : ": " + message)}");
        }
        return string.IsNullOrWhiteSpace(text) ? null : JsonNode.Parse(text);
    }

    private static string? TryMessage(string text)
    {
        try { return (string?)JsonNode.Parse(text)?["error"]?["message"]; }
        catch (JsonException) { return null; }
    }
}
