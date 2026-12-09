using System.Text.Json;
using System.Text.RegularExpressions;

namespace ModularBlazor.Modules.Ads.Server.Core.Settings;

/// <summary>
/// Header bidding (G2): Prebid.js in the browser and our own Prebid Server (PBS), the price buckets of the winning
/// bids, the bidders and their parameters, and the exchange rates. Off by default; a document saved before G2 has
/// none of this and reads as off.
/// </summary>
public sealed record PrebidSettings
{
    public bool Enabled { get; init; }

    /// <summary>Our Prebid Server's public address (<c>https://pbs.example.com</c>); needed for server bidders.</summary>
    public string? PbsUrl { get; init; }

    /// <summary>The account id PBS looks stored requests up by.</summary>
    public string AccountId { get; init; } = "ads";

    /// <summary>The browser's auction timeout in ms (starting value 800).</summary>
    public int TimeoutMs { get; init; } = 800;

    /// <summary>PBS's own timeout in ms; it sits 200–300 ms below <see cref="TimeoutMs"/> so its answer still arrives.</summary>
    public int PbsTimeoutMs { get; init; } = 550;

    /// <summary>After this many ms GAM is called with whatever bids arrived (or none).</summary>
    public int FailsafeMs { get; init; } = 3000;

    /// <summary>The request header the CDN puts the viewer's country in, e.g. <c>CF-IPCountry</c>.</summary>
    public string GeoHeader { get; init; } = "CF-IPCountry";

    /// <summary>How many of 100 page views send their auction summary (1–100).</summary>
    public int AnalyticsSamplePercent { get; init; } = 10;

    /// <summary>Price granularity of the winning bid's key-value, ascending; also the GAM line items.</summary>
    public IReadOnlyList<PriceBucket> Buckets { get; init; } =
        [new(3m, 0.01m), new(8m, 0.05m), new(20m, 0.5m)];

    public IReadOnlyList<Bidder> Bidders { get; init; } = [];

    /// <summary>Units of a currency per 1 USD, for the Prebid currency file. SAR and AED are pegs; KWD and EGP are set by an admin.</summary>
    public IReadOnlyList<ExchangeRate> Rates { get; init; } =
    [
        new("SAR", 3.75m), new("AED", 3.6725m), new("KWD", 0.31m), new("EGP", 50m)
    ];

    public const int MaxBidders = 20;
    public const int MaxBuckets = 10;
    public const int MaxParamsLength = 4000;

    public IEnumerable<string> Validate(IReadOnlySet<string> slotCodes)
    {
        if (PbsUrl is { Length: > 0 } url && !(Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http" && uri.AbsolutePath == "/" && uri.Query.Length == 0))
            yield return "Prebid Server's address is an http(s) origin like https://pbs.example.com.";
        if (!Patterns.AccountId().IsMatch(AccountId)) yield return "The Prebid account id is letters, digits, - and _ (at most 40).";
        if (TimeoutMs is < 100 or > 5000) yield return "The bidder timeout is 100–5000 ms.";
        if (FailsafeMs is < 500 or > 10000) yield return "The failsafe is 500–10000 ms.";
        if (PbsTimeoutMs is < 50 or > 5000) yield return "Prebid Server's timeout is 50–5000 ms.";
        if (PbsTimeoutMs >= TimeoutMs) yield return "Prebid Server's timeout must be below the bidder timeout, so its answer arrives in time.";
        if (TimeoutMs >= FailsafeMs) yield return "The bidder timeout must be below the failsafe.";
        if (!Patterns.HeaderName().IsMatch(GeoHeader)) yield return "The country header is a header name like CF-IPCountry.";
        if (AnalyticsSamplePercent is < 1 or > 100) yield return "The analytics sample is 1–100 %.";

        if (Buckets.Count is 0 or > MaxBuckets) yield return $"Between 1 and {MaxBuckets} price buckets.";
        var previous = 0m;
        foreach (var bucket in Buckets)
        {
            if (bucket.Increment is < 0.01m or > 5m || decimal.Round(bucket.Increment, 2) != bucket.Increment)
                yield return $"Price bucket up to {bucket.Max}: the step is 0.01–5 with at most two decimals.";
            if (bucket.Max <= previous || bucket.Max > 100m)
                yield return $"Price buckets rise: '{bucket.Max}' must be above {previous} and at most 100.";
            else if (bucket.Increment > 0 && decimal.Round((bucket.Max - previous) / bucket.Increment, 6) % 1 != 0)
                yield return $"Price bucket up to {bucket.Max}: the step {bucket.Increment} must fit the range from {previous}.";
            previous = bucket.Max;
        }

        if (Bidders.Count > MaxBidders) yield return $"At most {MaxBidders} bidders.";
        foreach (var code in Bidders.GroupBy(b => b.Code, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key))
            yield return $"The bidder '{code}' appears more than once.";
        foreach (var bidder in Bidders)
            foreach (var problem in bidder.Validate(slotCodes)) yield return problem;
        if (Enabled && !Bidders.Any(b => b.Enabled)) yield return "Header bidding can be on only with at least one enabled bidder.";
        if (Enabled && Bidders.Any(b => b.Enabled && b.Mode == BidderModes.Server) && string.IsNullOrWhiteSpace(PbsUrl))
            yield return "A server bidder needs Prebid Server's address.";

        foreach (var rate in Rates)
            if (!Patterns.Currency().IsMatch(rate.Currency) || rate.Currency == "USD" || rate.PerUsd is <= 0 or > 100000m)
                yield return $"Exchange rate '{rate.Currency}': a currency code other than USD and a rate above 0.";
        foreach (var code in Rates.GroupBy(r => r.Currency, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key))
            yield return $"The exchange rate '{code}' appears more than once.";
    }

    /// <summary>The price bucket's step for a CPM, or the last bucket's step above the last bucket.</summary>
    public decimal StepFor(decimal cpm) =>
        (Buckets.FirstOrDefault(b => cpm <= b.Max) ?? Buckets[^1]).Increment;
}

/// <summary>Bids up to <see cref="Max"/> USD (above the previous bucket) are rounded down to a multiple of <see cref="Increment"/>.</summary>
public sealed record PriceBucket(decimal Max, decimal Increment);

public static class BidderModes
{
    /// <summary>Called from our Prebid Server (keeps phones light; the only way to bid on AMP).</summary>
    public const string Server = "server";

    /// <summary>Called from the browser, for bidders that need it (cookie sync, or no server adapter).</summary>
    public const string Browser = "browser";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { Server, Browser };
}

/// <summary>A header-bidding partner: Prebid's bidder code and its parameters per slot type.</summary>
public sealed record Bidder
{
    public string Code { get; init; } = "";
    public bool Enabled { get; init; } = true;
    public string Mode { get; init; } = BidderModes.Server;

    /// <summary>Per slot type code (or <c>*</c> for all): the bidder's <c>params</c> as a JSON object.</summary>
    public IReadOnlyDictionary<string, string> Params { get; init; } = new Dictionary<string, string>();

    public IEnumerable<string> Validate(IReadOnlySet<string> slotCodes)
    {
        if (!Patterns.BidderCode().IsMatch(Code)) yield return $"Bidder code '{Code}': lower-case letters and digits (Prebid's code).";
        if (!BidderModes.All.Contains(Mode)) yield return $"Bidder '{Code}': mode is server or browser.";
        foreach (var (slot, json) in Params)
        {
            if (slot != "*" && !slotCodes.Contains(slot)) yield return $"Bidder '{Code}': parameters for an unknown slot type '{slot}'.";
            if (json.Length > PrebidSettings.MaxParamsLength) yield return $"Bidder '{Code}': parameters of '{slot}' are at most {PrebidSettings.MaxParamsLength} characters.";
            else if (!IsJsonObject(json)) yield return $"Bidder '{Code}': the parameters of '{slot}' are not a JSON object.";
        }
    }

    /// <summary>The parameters for a slot type: its own, else the <c>*</c> ones, else none.</summary>
    public string? ParamsFor(string slotCode) =>
        Params.TryGetValue(slotCode, out var own) ? own : Params.TryGetValue("*", out var any) ? any : null;

    private static bool IsJsonObject(string json)
    {
        try { return JsonDocument.Parse(json).RootElement.ValueKind == JsonValueKind.Object; }
        catch (JsonException) { return false; }
    }
}

public sealed record ExchangeRate(string Currency, decimal PerUsd);
