using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using ModularBlazor.Modules.Ads.Server.Core.Settings;
using ModularBlazor.Modules.Ads.Server.Infrastructure.Gam;
using ModularBlazor.Modules.Ads.Server.UseCases;
using ModularBlazor.Modules.Ads.Server.UseCases.Gam;
using Shouldly;
using Xunit;

namespace ModularBlazor.Modules.Ads.Server.IntegrationTests.Gam;

/// <summary>The GAM REST client against a fake Google: token exchange, request shapes, paging and errors.</summary>
public class GamRestPricingRulesTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly FakeGoogle _google = new();

    private GamRestPricingRules Client()
    {
        using var rsa = RSA.Create(2048);
        var key = JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["client_email"] = "sync@project.iam.gserviceaccount.com",
            ["private_key"] = rsa.ExportPkcs8PrivateKeyPem(),
            ["token_uri"] = "https://oauth2.example/token"
        });
        var options = Options.Create(new AdsOptions { Gam = new GamOptions { ServiceAccountJson = key, BaseUrl = "https://gam.example/v1/" } });
        return new GamRestPricingRules(new HttpClient(_google), new GoogleServiceAccount(key, TimeProvider.System), options);
    }

    private static readonly GamRuleSpec Egypt = new("ads-server: eg mobile", ["networks/42/geoTargets/2818"], [], "networks/42/deviceCategories/30001",
        [new GamFloor("DISPLAY", null, 0.05m), new GamFloor("DISPLAY", new AdSize(300, 250), 1.25m)]);

    [Fact]
    public async Task Create_signs_in_once_and_posts_the_rule()
    {
        var client = Client();
        _google.Reply("POST /v1/networks/42/pricingRules", """{"name":"networks/42/pricingRules/7"}""");
        (await client.CreateAsync("42", Egypt, Ct)).ShouldBe("networks/42/pricingRules/7");
        _google.Reply("POST /v1/networks/42/pricingRules:batchActivate", "{}");
        await client.ActivateAsync("42", ["networks/42/pricingRules/7"], Ct);

        _google.Requests.Count(r => r.Path == "/token").ShouldBe(1);
        var token = _google.Requests.First(r => r.Path == "/token");
        token.Body.ShouldContain("grant_type=urn%3Aietf%3Aparams%3Aoauth%3Agrant-type%3Ajwt-bearer");
        var create = _google.Requests.Single(r => r.Path == "/v1/networks/42/pricingRules");
        create.Authorization.ShouldBe("Bearer token-1");
        var body = JsonNode.Parse(create.Body)!;
        body["displayName"]!.GetValue<string>().ShouldBe("ads-server: eg mobile");
        body["targeting"]!["geoTargeting"]!["targetedGeos"]![0]!.GetValue<string>().ShouldBe("networks/42/geoTargets/2818");
        body["targeting"]!["technologyTargeting"]!["deviceCategoryTargeting"]!["targetedCategories"]![0]!.GetValue<string>()
            .ShouldBe("networks/42/deviceCategories/30001");
        var sized = body["pricingSubrules"]![1]!;
        sized["cpmThresholdType"]!.GetValue<string>().ShouldBe("FLOOR");
        sized["cpmThreshold"]!.ToJsonString().ShouldBe("""{"currencyCode":"USD","units":"1","nanos":250000000}""");
        sized["candidateSelector"]!["sizeSelector"]!["sizes"]![0]!["width"]!.GetValue<int>().ShouldBe(300);
        JsonNode.Parse(_google.Requests.Last().Body)!["names"]![0]!.GetValue<string>().ShouldBe("networks/42/pricingRules/7");
    }

    [Fact]
    public async Task A_rule_read_back_equals_the_rule_written()
    {
        var parsed = GamRestPricingRules.ParseRule(new JsonObject(GamRestPricingRules.Body(Egypt).Select(p => KeyValuePair.Create(p.Key, p.Value?.DeepClone())))
        {
            ["name"] = "networks/42/pricingRules/7",
            ["status"] = "ACTIVE"
        });
        parsed.Status.ShouldBe("ACTIVE");
        parsed.Spec.SameAs(Egypt).ShouldBeTrue();
    }

    [Fact]
    public async Task List_follows_pages_with_the_name_filter()
    {
        var client = Client();
        _google.Reply("GET /v1/networks/42/pricingRules", """{"pricingRules":[{"name":"n/1","displayName":"ads-server: sa any","status":"ACTIVE"}],"nextPageToken":"p2"}""");
        _google.Reply("GET /v1/networks/42/pricingRules", """{"pricingRules":[{"name":"n/2","displayName":"ads-server: kw any","status":"INACTIVE"}]}""");
        var rules = await client.ListAsync("42", "ads-server: ", Ct);
        rules.Select(r => r.Name).ShouldBe(["n/1", "n/2"]);
        var first = _google.Requests.First(r => r.Path.EndsWith("pricingRules"));
        Uri.UnescapeDataString(first.Query).ShouldContain("filter=displayName = \"ads-server: *\"");
        _google.Requests.Last().Query.ShouldContain("pageToken=p2");
    }

    [Fact]
    public async Task Countries_pick_the_country_not_a_region_with_the_same_code()
    {
        var client = Client();
        _google.Reply("GET /v1/networks/42/geoTargets", """
            {"geoTargets":[{"name":"networks/42/geoTargets/9","type":"PROVINCE","regionCode":"EG","parentNames":["networks/42/geoTargets/2818"]},
                           {"name":"networks/42/geoTargets/2818","type":"COUNTRY","regionCode":"EG"}]}
            """);
        (await client.CountriesAsync("42", ["EG"], Ct))["EG"].ShouldBe("networks/42/geoTargets/2818");
    }

    [Fact]
    public async Task An_error_names_the_status_and_googles_message_but_never_the_token()
    {
        var client = Client();
        _google.Reply("POST /v1/networks/42/pricingRules", """{"error":{"code":403,"message":"The caller does not have permission"}}""", HttpStatusCode.Forbidden);
        var error = await Should.ThrowAsync<GamException>(() => client.CreateAsync("42", Egypt, Ct));
        error.Message.ShouldBe("GAM answered 403 to POST networks/42/pricingRules: The caller does not have permission");
        error.Message.ShouldNotContain("token-1");
    }

    [Fact]
    public async Task A_broken_key_is_refused_before_any_call()
    {
        var options = Options.Create(new AdsOptions());
        var client = new GamRestPricingRules(new HttpClient(_google), new GoogleServiceAccount("not json", TimeProvider.System), options);
        await Should.ThrowAsync<GamException>(() => client.ListAsync("42", "x", Ct));
        _google.Requests.ShouldBeEmpty();
    }

    private sealed class FakeGoogle : HttpMessageHandler
    {
        private readonly Dictionary<string, Queue<(string Body, HttpStatusCode Status)>> _replies = [];
        private int _tokens;
        public List<(string Method, string Path, string Query, string Body, string? Authorization)> Requests { get; } = [];

        public void Reply(string key, string body, HttpStatusCode status = HttpStatusCode.OK)
        {
            if (!_replies.TryGetValue(key, out var queue)) _replies[key] = queue = new();
            queue.Enqueue((body, status));
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
            var path = Uri.UnescapeDataString(request.RequestUri!.AbsolutePath);
            Requests.Add((request.Method.Method, path, request.RequestUri.Query, body, request.Headers.Authorization?.ToString()));
            if (path == "/token")
                return Json($$"""{"access_token":"token-{{++_tokens}}","expires_in":3600}""", HttpStatusCode.OK);
            var key = $"{request.Method.Method} {path}";
            return _replies.TryGetValue(key, out var queue) && queue.Count > 0
                ? Json(queue.Peek().Body, queue.Count > 1 ? queue.Dequeue().Status : queue.Peek().Status)
                : Json("""{"error":{"message":"no reply for {{key}}"}}""", HttpStatusCode.NotFound);
        }

        private static HttpResponseMessage Json(string body, HttpStatusCode status) =>
            new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}
