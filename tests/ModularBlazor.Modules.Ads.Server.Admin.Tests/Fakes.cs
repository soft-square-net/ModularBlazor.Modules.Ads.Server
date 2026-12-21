using System.Net;
using System.Text;
using Microsoft.Extensions.Localization;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.Lookups;
using soft.square.net.ModularBlazor.Abstractions.MudTail;
using soft.square.net.ModularBlazor.Abstractions.Users;
using soft.square.net.ModularBlazor.Abstractions.Shell;
using soft.square.net.Share.All.Localization;

namespace ModularBlazor.Modules.Ads.Server.Admin.Tests;

/// <summary>What every component test registers: the module's texts through the platform's own localizer, a fake API.</summary>
public abstract class AdsTestContext : BunitContext
{
    protected FakeApi Api { get; } = new();
    protected IUserNameService Names { get; } = Substitute.For<IUserNameService>();
    protected ILookupService Lookups { get; } = Substitute.For<ILookupService>();
    protected IModuleDialogs Dialogs { get; } = Substitute.For<IModuleDialogs>();

    protected AdsTestContext()
    {
        // The host's localizer: each assembly's embedded i18n/{culture}.json, keys are the English texts.
        Services.AddSingleton<IStringLocalizerFactory>(new EmbeddedJsonStringLocalizerFactory());
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(Api) { BaseAddress = new Uri("http://localhost/") });
        Services.AddSingleton(factory);
        Names.ResolveAsync(Arg.Any<IEnumerable<string?>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string> { ["u1"] = "Mona Adel" }));
        Services.AddSingleton(Names);
        Lookups.SearchAsync("content.posts", Arg.Any<LookupQuery>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new LookupPage(
                [new LookupItem("7", "Obituary of a poet") { Extra = new Dictionary<string, string?> { ["PublicId"] = "abc123" } }], false)));
        Lookups.ResolveAsync("taxonomies.terms", Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<IReadOnlyList<LookupFilter>?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<LookupItem>>([new LookupItem("12", "Sport")]));
        Services.AddSingleton(Lookups);
        Dialogs.FindProvider(PickerCapabilities.Term).Returns("Module.Taxonomies/pick-terms");
        Services.AddSingleton(Dialogs);
        Services.AddScoped<MudTailRuntime>();
        JSInterop.Mode = JSRuntimeMode.Loose;
        ComponentFactories.AddStub<PageHeader>();
    }

    /// <summary>Runs <paramref name="test"/> with the UI in <paramref name="culture"/>, as a user who chose that language.</summary>
    protected static void InCulture(string culture, Action test)
    {
        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(culture);
            test();
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }
}

/// <summary>
/// The module's API answered from memory: the settings (saved back on PUT, as the next version), the posts without ads,
/// and the GAM status. Every call and every request body is recorded.
/// </summary>
public sealed class FakeApi : HttpMessageHandler
{
    public List<(string Method, string Path)> Calls { get; } = [];
    public List<string> Bodies { get; } = [];
    public bool KeyConfigured { get; set; } = true;
    public string Starter { get; set; } = "{}";

    public string Settings { get; set; } = """
        { "version": 3, "starter": false, "savedBy": "u1", "savedAt": "2026-12-09T09:00:00Z",
          "settings": { "enabled": true, "gamNetworkCode": "1234567", "adSensePublisherId": "ca-pub-1234567890123456", "cmp": "google",
            "labels": { "ar": "إعلان", "en": "Advertisement" },
            "slots": [ { "code": "top-banner", "kind": "top-banner", "adUnit": "{section}/top",
                         "sizes": [ { "minWidth": 0, "sizes": [ { "width": 320, "height": 50 } ] }, { "minWidth": 768, "sizes": [ { "width": 728, "height": 90 } ] } ],
                         "reserve": { "mobile": 100, "desktop": 250 } },
                       { "code": "rail", "kind": "rail", "adUnit": "{section}/rail", "placeable": false,
                         "sizes": [ { "minWidth": 768, "sizes": [ { "width": 300, "height": 600 } ] } ], "reserve": { "mobile": 0, "desktop": 600 } } ],
            "placement": { "maxPlacedPerPage": 4 },
            "sections": [ { "section": "*", "off": false, "slots": [ "top-banner", "rail" ], "inArticleEvery": 4, "inArticleMax": 3 } ],
            "tiers": [ { "code": "eg", "name": "Egypt", "countries": [ "EG" ] }, { "code": "row", "name": "Rest of world", "countries": [] } ],
            "defaultTier": "row",
            "floors": [ { "tier": "eg", "format": "display", "size": "*", "device": "any", "cpmUsd": 0.05 } ],
            "houseAlwaysWinsCountries": [ "EG" ], "adsTxtLines": [], "lazy": { "fetchMarginPercent": 200, "renderMarginPercent": 100 },
            "prebid": { "enabled": true, "pbsUrl": "https://pbs.example.com", "accountId": "ads", "timeoutMs": 800, "pbsTimeoutMs": 550, "failsafeMs": 3000,
                        "geoHeader": "CF-IPCountry", "analyticsSamplePercent": 10,
                        "buckets": [ { "max": 3, "increment": 0.01 }, { "max": 8, "increment": 0.05 } ],
                        "bidders": [ { "code": "rubicon", "enabled": true, "mode": "server", "params": { "*": "{\"zoneId\":1}" } } ],
                        "rates": [ { "currency": "SAR", "perUsd": 3.75 } ] } } }
        """;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.PathAndQuery;
        Calls.Add((request.Method.Method, path));
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        if (body.Length > 0) Bodies.Add(body);
        return (request.Method.Method, path) switch
        {
            ("GET", "/api/ads/settings") => Json(Settings),
            ("GET", "/api/ads/settings/starter") => Json(Starter),
            ("GET", var a) when a.StartsWith("/api/ads/advertisers", StringComparison.Ordinal) => Json("""
                { "items": [ { "id": 1, "version": 1, "advertiser": { "name": "Tamr Co", "status": "active" }, "updatedBy": "u1", "updatedAt": "2026-12-09T09:00:00Z" } ], "page": 1, "pageSize": 20, "total": 1 }
                """),
            ("POST", "/api/ads/advertisers") => Json("""
                { "id": 2, "version": 1, "advertiser": { "name": "Nile Books", "status": "active" }, "updatedBy": "u1", "updatedAt": "2026-12-09T09:00:00Z" }
                """, HttpStatusCode.Created),
            ("GET", "/api/ads/campaigns/options") => Json("""
                { "slotTypes": [ { "code": "top-banner", "kind": "top-banner", "sizes": [ "728x90" ] } ],
                  "tiers": [ { "code": "sa", "name": "Saudi Arabia", "currency": "SAR", "perUsd": 3.75 }, { "code": "eg", "name": "Egypt", "currency": "EGP", "perUsd": 50 } ],
                  "currencies": [ "USD", "SAR", "EGP" ] }
                """),
            ("GET", "/api/ads/campaigns/7") => Json($$"""
                { "campaign": {{Campaign}}, "creatives": [ { "id": 3, "version": 4, "campaignId": 7, "status": "draft", "updatedBy": "u1", "updatedAt": "2026-12-09T09:00:00Z",
                    "creative": { "kind": "image", "width": 728, "height": 90, "alt": "Dates", "imageUrl": "/api/storage/public/acme/f1/a.png", "clickUrl": "https://example.com" } } ] }
                """),
            ("PUT", "/api/ads/campaigns/7") => Json(Campaign),
            ("GET", var report) when report.StartsWith("/api/ads/campaigns/7/report", StringComparison.Ordinal) =>
                report.Contains("format=csv", StringComparison.Ordinal)
                    ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("day,creative\r\n2027-03-03,3\r\n", Encoding.UTF8, "text/csv") }
                    : Json("""
                        { "campaignId": 7, "name": "Dates", "pricing": "cpm", "from": "2027-02-02", "to": "2027-03-03", "currency": "USD",
                          "rows": [ { "day": "2027-03-02", "creativeId": 3, "shown": 3000, "clicks": 25, "ctr": 0.0083, "won": 35, "lost": 15, "deliveredValueUsd": 20 },
                                    { "day": "2027-03-03", "creativeId": 3, "shown": 100, "clicks": 1, "ctr": 0.01, "won": 1, "lost": 0, "deliveredValueUsd": 0.8 } ],
                          "totals": { "shown": 3100, "clicks": 26, "ctr": 0.0084, "won": 36, "lost": 15, "deliveredValueUsd": 20.8 },
                          "goal": { "pricing": "cpm", "impressionGoal": 1000, "evenPacing": true, "shownTotal": 250, "targetToDate": 300, "remaining": 750, "pacing": "behind" } }
                        """),
            ("POST", "/api/ads/creatives/3/approve") => Json("""
                { "id": 3, "version": 5, "campaignId": 7, "status": "approved", "creative": { "kind": "image" }, "updatedBy": "u1", "updatedAt": "2026-12-09T09:00:00Z" }
                """),
            ("PUT", "/api/ads/settings") => Json(Saved(body)),
            ("GET", var p) when p.StartsWith("/api/ads/ads-off", StringComparison.Ordinal) => Json("""
                { "items": [ { "publicId": "abc123", "reason": "نعي", "setBy": "u1", "setAt": "2026-12-09T09:00:00Z" } ], "page": 1, "pageSize": 20, "total": 1 }
                """),
            ("GET", "/api/ads/gam/status") => Json($$"""{ "keyConfigured": {{(KeyConfigured ? "true" : "false")}}, "networkCode": "1234567", "lastRun": null }"""),
            ("POST", "/api/ads/gam/sync?dryRun=true") => Json("""
                { "dryRun": true, "succeeded": true, "settingsVersion": 3, "changes": [ { "action": "create", "rule": "ads-server: eg any", "detail": "display all sizes ≥ $0.05" } ], "problems": [] }
                """),
            ("GET", "/api/ads/prebid/line-items") => Json("""
                { "totalLineItems": 424, "orders": [ { "name": "ads-server: prebid 1", "firstCpm": 0.01, "lastCpm": 20, "lineItems": 424 } ], "sizes": [ "728x90" ], "problems": [],
                  "notes": [ "The line items match hb_pb (the winning price, whichever bidder won), not one bidder: the house bidder's wins are served by these same line items, so house needs no extra ones and the 450-per-order limit is unchanged." ] }
                """),
            ("GET", var m) when m.StartsWith("/api/ads/prebid/measurement", StringComparison.Ordinal) => Json("""
                { "fromDay": 20261203, "toDay": 20261209,
                  "bidders": [ { "tier": "sa", "bidder": "rubicon", "bids": 100, "won": 20, "timeouts": 30, "noBids": 0, "belowFloor": 5, "medianBid": 0.2, "winRate": 0.2 } ],
                  "tiers": [ { "tier": "sa", "won": 1000, "medianWinningBid": 0.5, "currentFloor": 0.05, "suggestedFloor": 0.3, "fillLost": 0.05 },
                             { "tier": "eg", "won": 10, "medianWinningBid": 0.1, "currentFloor": 0.05, "suggestedFloor": null, "fillLost": null } ] }
                """),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound)
        };
    }

    private static string Saved(string body)
    {
        var save = System.Text.Json.Nodes.JsonNode.Parse(body)!;
        return $$"""{ "version": {{save["basedOn"]!.GetValue<int>() + 1}}, "starter": false, "savedBy": "u1", "savedAt": "2026-12-09T10:00:00Z", "settings": {{save["settings"]!.ToJsonString()}} }""";
    }

    private const string Campaign = """
        { "id": 7, "version": 2, "advertiserName": "Tamr Co", "creatives": 1, "approved": 0, "updatedBy": "u1", "updatedAt": "2026-12-09T09:00:00Z",
          "campaign": { "advertiserId": 1, "name": "Dates", "pricing": "cpm", "from": "2027-02-01", "to": "2027-02-28", "status": "active",
                        "prices": [ { "tier": "eg", "amount": 25, "currency": "EGP" } ], "targeting": { "slotTypes": [], "sections": [], "tiers": [], "languages": [], "devices": [] } } }
        """;

    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) => new(status)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json")
    };
}
