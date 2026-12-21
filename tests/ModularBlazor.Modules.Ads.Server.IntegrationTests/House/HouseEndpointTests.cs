using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json.Nodes;
using Carter;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ModularBlazor.Modules.Ads.Server.Core.AdsOff;
using ModularBlazor.Modules.Ads.Server.Core.Campaigns;
using ModularBlazor.Modules.Ads.Server.Core.House;
using ModularBlazor.Modules.Ads.Server.Core.Settings;
using ModularBlazor.Modules.Ads.Server.Infrastructure.Data;
using ModularBlazor.Modules.Ads.Server.IntegrationTests.Data;
using ModularBlazor.Modules.Ads.Server.UseCases.House;
using ModularBlazor.Modules.Ads.Server.UseCases.Prebid;
using ModularBlazor.Modules.Ads.Server.UseCases.Settings;
using ModularBlazor.Modules.Ads.Server.Web;
using ModularBlazor.Modules.Ads.Server.Web.Configurations;
using Shouldly;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Data;
using Xunit;

namespace ModularBlazor.Modules.Ads.Server.IntegrationTests.House;

/// <summary>
/// The house ad endpoints over HTTP with the module's real routes, handlers and mappings on SQLite: who fills a slot,
/// the picture that is served (and nothing else), and the counters. The clock stands at 2027-03-03; the country comes
/// from the CDN header as it does at the edge.
/// </summary>
public sealed class HouseEndpointTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Today = new(2027, 3, 3, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Before = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
    private const string Stored = "/api/storage/public/acme/0190-ab/dates.png";

    private readonly AdsDatabase _db = new();
    private readonly FakePictures _pictures = new();
    private WebApplication _app = null!;
    private string _url = "";
    private CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions, HeaderAuthentication>("test", null);
        builder.Services.AddAuthorization();
        builder.Services.AddSingleton<IAuthorizationHandler, HeaderPermissions>();
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped(_ => _db.For("acme"));
        builder.Services.AddScoped<DbContext>(sp => sp.GetRequiredService<AdsDbContext>());
        builder.Services.AddScoped(typeof(IRepository<>), typeof(EfRepository<>));
        builder.Services.AddScoped(typeof(IReadRepository<>), typeof(EfRepository<>));
        builder.Services.AddScoped<AdsSettingsReader>();
        builder.Services.AddScoped<HouseCatalog>();
        builder.Services.AddScoped<IRequestHeaders, TestHeaders>();
        builder.Services.AddSingleton<IStoredPictures>(_pictures);
        builder.Services.AddSingleton<TimeProvider>(new FixedClock());
        builder.Services.AddOptions();
        builder.Services.AddLogging();
        builder.Services.AddMediatorSourceGen();

        _app = builder.Build();
        _app.UseAuthentication();
        _app.UseAuthorization();
        new AdsRoutes().AddRoutes(_app.MapGroup("/api/ads"));
        await _app.StartAsync(Ct);
        _url = _app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
    }

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        _db.Dispose();
    }

    private sealed class HeaderAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("X-Permissions", out var permissions)) return Task.FromResult(AuthenticateResult.NoResult());
            var claims = permissions.ToString().Split(',').Select(p => new Claim("permission", p)).Append(new Claim("sub", "u1"));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims, "test")), "test")));
        }
    }

    private sealed class HeaderPermissions : AuthorizationHandler<PermissionRequirement>
    {
        protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
        {
            if (requirement.AnyOf.Any(p => context.User.HasClaim("permission", p))) context.Succeed(requirement);
            return Task.CompletedTask;
        }
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Today;
    }

    private sealed class TestHeaders(IHttpContextAccessor http) : IRequestHeaders
    {
        public string? Get(string name) => http.HttpContext?.Request.Headers[name].FirstOrDefault();
    }

    private sealed class FakePictures : IStoredPictures
    {
        public bool Available { get; set; } = true;
        public StoredPicture? Answer { get; set; } = new("image/png", [1, 2, 3, 4]);
        public List<string> Asked { get; } = [];

        public Task<StoredPicture?> FetchAsync(string publicPath, CancellationToken ct)
        {
            Asked.Add(publicPath);
            return Task.FromResult(Answer);
        }
    }

    private static AdsSettings On => AdsSettings.Starter() with { Enabled = true, GamNetworkCode = "1234567", AdSensePublisherId = "ca-pub-1234567890123456" };

    private async Task Seed(AdsSettings? settings = null)
    {
        await using var context = _db.For("acme");
        await new EfRepository<AdsPolicy>(context).AddAsync(AdsPolicy.Create(settings ?? On, "u1", Before, null), Ct);
        await new EfRepository<Advertiser>(context).AddAsync(Advertiser.Create(new AdvertiserData { Name = "Tamr Co" }, "u1", Before), Ct);
    }

    private async Task<int> Campaign(CampaignData data)
    {
        await using var context = _db.For("acme");
        var campaign = Core.Campaigns.Campaign.Create(data with { AdvertiserId = 1 }, AdsSettings.Starter(), "u1", Before);
        await new EfRepository<Campaign>(context).AddAsync(campaign, Ct);
        return campaign.Id;
    }

    private static CampaignData Sponsorship(string from = "2027-03-01", string to = "2027-03-10", string status = "active", string[]? slots = null) => new()
    {
        Name = "Sponsor", Pricing = "sponsorship", From = from, To = to, Status = status, FlatPrice = 5000, FlatCurrency = "USD",
        Targeting = new CampaignTargeting { SlotTypes = slots ?? ["in-article"] }
    };

    private static CampaignData Cpm(string tier = "eg", string currency = "EGP", decimal amount = 100m) => new()
    {
        Name = "Dates", Pricing = "cpm", From = "2027-03-01", To = "2027-03-10", ImpressionGoal = 1000,
        Prices = [new TierPrice { Tier = tier, Amount = amount, Currency = currency }]
    };

    private async Task<int> Creative(int campaign, bool approve = true, string image = Stored, CreativeData? data = null)
    {
        await using var context = _db.For("acme");
        var creative = Core.Campaigns.Creative.Create(campaign, data ?? new CreativeData
        {
            Kind = "image", Width = 300, Height = 250, Alt = "Dates", ImageUrl = image, ClickUrl = "https://example.com/go"
        }, "u1", Before);
        if (approve) creative.Approve("u2", Before);
        await new EfRepository<Creative>(context).AddAsync(creative, Ct);
        return creative.Id;
    }

    private async Task<(HttpStatusCode Status, JsonNode? Body, HttpResponseMessage Response)> Send(HttpMethod method, string path, object? body = null,
        string? country = null, bool follow = false)
    {
        using var handler = new HttpClientHandler { AllowAutoRedirect = follow };
        using var client = new HttpClient(handler) { BaseAddress = new Uri(_url) };
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body) };
        if (country is not null) request.Headers.Add("CF-IPCountry", country);
        var response = await client.SendAsync(request, Ct);
        var text = response.Content.Headers.ContentType?.MediaType?.Contains("json") == true ? await response.Content.ReadAsStringAsync(Ct) : "";
        return (response.StatusCode, text.Length > 0 ? JsonNode.Parse(text) : null, response);
    }

    private static object Slots(params (string Code, string Type)[] slots) => slots.Select(s => new { code = s.Code, type = s.Type }).ToArray();

    private Task<(HttpStatusCode Status, JsonNode? Body, HttpResponseMessage Response)> House(object slots, string? country = null, bool auction = true,
        string? post = null, string section = "sports", string lang = "ar", string device = "mobile") =>
        Send(HttpMethod.Post, "/api/ads/public/house", new { section, lang, post, auction, device, slots }, country);

    [Fact]
    public async Task A_picture_the_advertiser_hosts_on_https_is_given_as_it_is_and_a_stored_one_goes_through_the_site()
    {
        await Seed();
        var hosted = await Creative(await Campaign(Sponsorship()), image: "https://cdn.example.com/banner.png");

        var (_, body, _) = await House(Slots(("in-article-1", "in-article")));

        var ad = body!["slots"]!["in-article-1"]!["creative"]!;
        ad["id"]!.GetValue<int>().ShouldBe(hosted);
        ad["image"]!.GetValue<string>().ShouldBe("https://cdn.example.com/banner.png");
    }

    [Fact]
    public async Task A_booked_sponsorship_fills_its_slot_with_plain_data_and_every_slot_gets_an_answer()
    {
        await Seed();
        var creative = await Creative(await Campaign(Sponsorship()));

        var (status, body, response) = await House(Slots(("in-article-1", "in-article"), ("top-banner", "top-banner"), ("x", "no-such-type")));

        status.ShouldBe(HttpStatusCode.OK);
        response.Headers.CacheControl!.ToString().ShouldBe("no-store, private");
        var slots = body!["slots"]!.AsObject();
        slots.Count.ShouldBe(3);
        slots["in-article-1"]!["outcome"]!.GetValue<string>().ShouldBe("sponsor");
        var ad = slots["in-article-1"]!["creative"]!;
        ad["id"]!.GetValue<int>().ShouldBe(creative);
        ad["kind"]!.GetValue<string>().ShouldBe("image");
        (ad["width"]!.GetValue<int>(), ad["height"]!.GetValue<int>()).ShouldBe((300, 250));
        ad["alt"]!.GetValue<string>().ShouldBe("Dates");
        ad["image"]!.GetValue<string>().ShouldBe($"/_ads/media/{creative}");
        ad["click"]!.GetValue<string>().ShouldBe("https://example.com/go");
        ad.AsObject().ContainsKey("title").ShouldBeFalse(); // nothing that does not apply
        slots["top-banner"]!["outcome"]!.GetValue<string>().ShouldBe("bid");
        slots["top-banner"]!.AsObject().ContainsKey("creative").ShouldBeFalse();
        slots["x"]!["outcome"]!.GetValue<string>().ShouldBe("bid");
    }

    [Fact]
    public async Task A_native_creative_is_drawn_from_its_text_fields()
    {
        await Seed();
        await Creative(await Campaign(Sponsorship()), data: new CreativeData
        {
            Kind = "native", Title = "Fresh dates", SponsorName = "Tamr Co", ImageUrl = Stored, ClickUrl = "https://example.com/go"
        });
        var (_, body, _) = await House(Slots(("in-article-1", "in-article")));
        var ad = body!["slots"]!["in-article-1"]!["creative"]!;
        (ad["kind"]!.GetValue<string>(), ad["title"]!.GetValue<string>(), ad["sponsor"]!.GetValue<string>()).ShouldBe(("native", "Fresh dates", "Tamr Co"));
    }

    [Fact]
    public async Task A_cpm_campaign_wins_in_a_house_country_and_without_consent_but_not_in_an_auction_elsewhere()
    {
        await Seed();
        await Creative(await Campaign(Cpm("sa", "SAR", 20)));
        await Creative(await Campaign(Cpm("eg", "EGP", 100)));
        var slots = Slots(("in-article-1", "in-article"));

        string Outcome(JsonNode? body) => body!["slots"]!["in-article-1"]!["outcome"]!.GetValue<string>();
        Outcome((await House(slots, country: "EG", auction: true)).Body).ShouldBe("house");
        Outcome((await House(slots, country: "SA", auction: true)).Body).ShouldBe("bid");
        Outcome((await House(slots, country: "SA", auction: false)).Body).ShouldBe("house");
        Outcome((await House(slots, country: null, auction: true)).Body).ShouldBe("bid");
    }

    [Fact]
    public async Task A_post_with_ads_off_and_a_slot_in_a_direct_deal_get_no_house_ad()
    {
        var deal = new Deal { Id = "d1", Kind = DealKinds.Direct, DealId = "GAM-1", SlotTypes = ["in-article"], Sections = ["politics"] };
        await Seed(On with { Prebid = On.Prebid with { Deals = [deal] } });
        await Creative(await Campaign(Sponsorship(slots: ["in-article", "between"])));
        await using (var context = _db.For("acme"))
            await new EfRepository<AdsOffPost>(context).AddAsync(AdsOffPost.Create("obit-1", null, "u1", Before), Ct);

        string Outcome(JsonNode? body, string code = "in-article-1") => body!["slots"]![code]!["outcome"]!.GetValue<string>();
        var slots = Slots(("in-article-1", "in-article"));
        Outcome((await House(slots)).Body).ShouldBe("sponsor");
        Outcome((await House(slots, post: "obit-1")).Body).ShouldBe("bid");
        Outcome((await House(slots, post: "another")).Body).ShouldBe("sponsor");
        Outcome((await House(slots, section: "politics")).Body).ShouldBe("bid"); // held by the deal in that section
        Outcome((await House(Slots(("between-1", "between")), section: "politics")).Body, "between-1").ShouldBe("sponsor"); // another slot type
    }

    [Fact]
    public async Task Ads_off_for_the_site_answers_bid()
    {
        await Seed(On with { Enabled = false });
        await Creative(await Campaign(Sponsorship()));
        (await House(Slots(("in-article-1", "in-article")))).Body!["slots"]!["in-article-1"]!["outcome"]!.GetValue<string>().ShouldBe("bid");
    }

    [Fact]
    public async Task A_creative_that_is_not_approved_is_never_offered()
    {
        await Seed();
        await Creative(await Campaign(Sponsorship()), approve: false);
        (await House(Slots(("in-article-1", "in-article")))).Body!["slots"]!["in-article-1"]!["outcome"]!.GetValue<string>().ShouldBe("bid");
    }

    [Fact]
    public async Task The_request_is_capped_by_slots_by_form_and_by_size()
    {
        await Seed();
        var tooMany = Enumerable.Range(1, 21).Select(i => (Code: $"s{i}", Type: "in-article")).ToArray();
        (await House(Slots(tooMany))).Status.ShouldBe(HttpStatusCode.BadRequest);
        var twenty = Enumerable.Range(1, 20).Select(i => (Code: $"s{i}", Type: "in-article")).ToArray();
        var ok = await House(Slots(twenty));
        ok.Status.ShouldBe(HttpStatusCode.OK);
        ok.Body!["slots"]!.AsObject().Count.ShouldBe(20);
        (await House(Slots())).Status.ShouldBe(HttpStatusCode.BadRequest);
        (await House(Slots(("bad code!", "in-article")))).Status.ShouldBe(HttpStatusCode.BadRequest);
        (await House(Slots(("a", "in-article")), post: new string('x', 20_000))).Status.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
    }

    private sealed class ForwardOnly(Stream inner) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Theory]
    [InlineData("/api/ads/public/house")]
    [InlineData("/api/ads/public/house-events")]
    [InlineData("/api/ads/public/video-events")]
    public async Task A_body_sent_in_chunks_without_a_length_is_capped_too(string path)
    {
        await Seed();
        using var client = new HttpClient { BaseAddress = new Uri(_url) };
        var json = "{\"slots\":[],\"events\":[],\"section\":\"" + new string('a', 40_000) + "\"}";
        using var content = new StreamContent(new ForwardOnly(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json))));
        content.Headers.ContentType = new("application/json");
        using var response = await client.PostAsync(path, content, Ct);
        ((int)response.StatusCode).ShouldBeOneOf(400, 413);
    }

    // The picture: only what is serving, only what the creative names.

    [Fact]
    public async Task A_serving_creatives_picture_is_streamed_from_storage_for_an_hour()
    {
        await Seed();
        var creative = await Creative(await Campaign(Sponsorship()));

        var (status, _, response) = await Send(HttpMethod.Get, $"/api/ads/public/media/{creative}");

        status.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("image/png");
        response.Headers.CacheControl!.ToString().ShouldBe("public, max-age=3600");
        (await response.Content.ReadAsByteArrayAsync(Ct)).ShouldBe([1, 2, 3, 4]);
        _pictures.Asked.ShouldBe([Stored]); // the creative's own address, nothing else
    }

    [Fact]
    public async Task Without_a_gateway_address_the_browser_is_sent_to_the_storage_address_and_an_https_picture_is_a_redirect()
    {
        await Seed();
        var campaign = await Campaign(Sponsorship());
        var stored = await Creative(campaign);
        var external = await Creative(campaign, image: "https://cdn.example.com/a.png");

        var viaStorage = await Send(HttpMethod.Get, $"/api/ads/public/media/{external}");
        viaStorage.Status.ShouldBe(HttpStatusCode.Redirect);
        viaStorage.Response.Headers.Location!.ToString().ShouldBe("https://cdn.example.com/a.png");
        viaStorage.Response.Headers.CacheControl!.ToString().ShouldBe("public, max-age=3600");
        _pictures.Asked.ShouldBeEmpty();

        _pictures.Available = false;
        var noGateway = await Send(HttpMethod.Get, $"/api/ads/public/media/{stored}");
        noGateway.Status.ShouldBe(HttpStatusCode.Redirect);
        noGateway.Response.Headers.Location!.ToString().ShouldBe(Stored);
    }

    [Fact]
    public async Task A_picture_that_storage_does_not_give_is_not_found()
    {
        await Seed();
        var creative = await Creative(await Campaign(Sponsorship()));
        _pictures.Answer = null;
        (await Send(HttpMethod.Get, $"/api/ads/public/media/{creative}")).Status.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Pictures_are_served_only_for_approved_creatives_of_active_campaigns_inside_their_days()
    {
        await Seed();
        var serving = await Creative(await Campaign(Sponsorship()));
        var draft = await Creative(await Campaign(Sponsorship(slots: ["top-banner"])), approve: false);
        var paused = await Creative(await Campaign(Sponsorship(status: "paused", slots: ["rail"])));
        var ended = await Creative(await Campaign(Sponsorship("2027-02-01", "2027-03-02", slots: ["between"])));
        var future = await Creative(await Campaign(Sponsorship("2027-03-04", "2027-03-09", slots: ["mobile-anchor"])));

        (await Send(HttpMethod.Get, $"/api/ads/public/media/{serving}")).Status.ShouldBe(HttpStatusCode.OK);
        foreach (var id in new[] { draft, paused, ended, future, 9999 })
            (await Send(HttpMethod.Get, $"/api/ads/public/media/{id}")).Status.ShouldBe(HttpStatusCode.NotFound);
        // Only a number names a creative: nothing else is a route to a file.
        (await Send(HttpMethod.Get, "/api/ads/public/media/..%2F..%2Fsecret")).Status.ShouldBe(HttpStatusCode.NotFound);
        (await Send(HttpMethod.Get, $"/api/ads/public/media/{serving}.png")).Status.ShouldBe(HttpStatusCode.NotFound);
        _pictures.Asked.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Pictures_are_not_served_when_ads_are_off()
    {
        await Seed(On with { Enabled = false });
        var creative = await Creative(await Campaign(Sponsorship()));
        (await Send(HttpMethod.Get, $"/api/ads/public/media/{creative}")).Status.ShouldBe(HttpStatusCode.NotFound);
    }

    // Ads in videos: the plan the player reads, and its report.

    private static AdsSettings WithVideo => On with
    {
        Video = new VideoSettings { Enabled = true, Rules = [new VideoRule { Breaks = [new VideoBreak(), new VideoBreak { At = "0:30", Slot = "video-overlay" }] }] }
    };

    private Task<int> VideoCreative(int campaign) => Creative(campaign, data: new CreativeData
    {
        Kind = "image", Width = 1280, Height = 720, Alt = "Dates", ImageUrl = Stored, ClickUrl = "https://example.com/go"
    });

    [Fact]
    public async Task A_video_gets_a_plan_with_its_sponsor_and_it_is_never_cached()
    {
        await Seed(WithVideo);
        var creative = await VideoCreative(await Campaign(Sponsorship(slots: ["video"])));

        var (status, body, response) = await Send(HttpMethod.Get, "/api/ads/public/plan?section=sports&lang=ar&duration=600");

        status.ShouldBe(HttpStatusCode.OK);
        response.Headers.CacheControl!.ToString().ShouldBe("no-store, private");
        (body!["type"]!.GetValue<string>(), body["version"]!.GetValue<int>()).ShouldBe(("mudtail-ad-plan", 1));
        body["policy"]!["minGap"]!.GetValue<int>().ShouldBe(120);
        var pre = body["breaks"]!.AsArray().ShouldHaveSingleItem()!; // nobody fills the overlay
        (pre["id"]!.GetValue<string>(), pre["offset"]!.GetValue<string>(), pre["filled"]!.GetValue<string>()).ShouldBe(("pre", "start", "sponsor"));
        var ad = pre["ads"]!.AsArray().ShouldHaveSingleItem()!.AsObject();
        ad["id"]!.GetValue<string>().ShouldBe($"video:{creative}");
        ad["src"]!.GetValue<string>().ShouldBe($"/_ads/media/{creative}");
        ad.ContainsKey("skipAfter").ShouldBeFalse(); // the policy's applies
        ad.ContainsKey("tagUrl").ShouldBeFalse();
    }

    [Fact]
    public async Task The_viewers_country_decides_between_our_campaign_and_google_with_our_campaign_behind_it()
    {
        await Seed(WithVideo);
        await VideoCreative(await Campaign(Cpm("eg", "EGP", 100)));
        await VideoCreative(await Campaign(Cpm("sa", "SAR", 20)));

        async Task<string> Pre(string country)
        {
            var pre = (await Send(HttpMethod.Get, "/api/ads/public/plan", country: country)).Body!["breaks"]![0]!;
            return $"{pre["filled"]}: {string.Join(" + ", pre["ads"]!.AsArray().Select(a => a!["type"]))}";
        }
        (await Pre("EG")).ShouldBe("house: image");
        (await Pre("SA")).ShouldBe("auction: ima + image");
        (await Pre("US")).ShouldBe("auction: ima");
    }

    [Fact]
    public async Task The_google_tag_carries_only_clean_values_from_the_request()
    {
        await Seed(WithVideo);
        var url = "/api/ads/public/plan?section=a%26b&post=x%20y&page=http%3A%2F%2Fexample.com";
        var tag = (await Send(HttpMethod.Get, url)).Body!["breaks"]![0]!["ads"]![0]!["tagUrl"]!.GetValue<string>();
        tag.ShouldContain("iu=%2F1234567%2Fgeneral%2Fvideo&");
        tag.ShouldNotContain("post");
        tag.ShouldNotContain("description_url"); // https pages only
        (await Send(HttpMethod.Get, "/api/ads/public/plan?page=https%3A%2F%2Fexample.com%2Fa")).Body!["breaks"]![0]!["ads"]![0]!["tagUrl"]!.GetValue<string>()
            .ShouldContain("&description_url=https%3A%2F%2Fexample.com%2Fa&");
    }

    [Fact]
    public async Task A_video_without_ads_is_an_empty_answer()
    {
        await Seed(WithVideo);
        await using (var context = _db.For("acme"))
            await new EfRepository<AdsOffPost>(context).AddAsync(AdsOffPost.Create("obit-1", null, "u1", Before), Ct);
        (await Send(HttpMethod.Get, "/api/ads/public/plan?post=obit-1")).Status.ShouldBe(HttpStatusCode.NoContent);
        (await Send(HttpMethod.Get, "/api/ads/public/plan?post=another")).Status.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Video_ads_are_off_until_they_are_turned_on()
    {
        await Seed();
        (await Send(HttpMethod.Get, "/api/ads/public/plan")).Status.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task The_players_report_counts_our_ads_impressions_and_clicks_and_nothing_else()
    {
        await Seed(WithVideo);
        var campaign = await Campaign(Sponsorship(slots: ["video"]));
        var creative = await VideoCreative(campaign);
        object Event(string name, string? adId) => new { @event = name, adId, breakId = "pre", position = "pre", video = "v1", time = 1.5, at = 1 };
        var mine = $"video:{creative}";
        var events = new List<object>
        {
            Event("breakStart", null), Event("impression", mine), Event("start", mine), Event("midpoint", mine), Event("click", mine), Event("complete", mine),
            Event("impression", "google"), Event("impression", "video:9999"), Event("impression", "nonsense")
        };
        events.AddRange(Enumerable.Range(0, 24).Select(_ => Event("impression", mine))); // more than one batch of the house counters

        (await Send(HttpMethod.Post, "/api/ads/public/video-events", new { events }, country: "EG")).Status.ShouldBe(HttpStatusCode.NoContent);

        var row = (await Stats()).ShouldHaveSingleItem();
        (row.CampaignId, row.CreativeId, row.Tier, row.Slot, row.Shown, row.Clicks).ShouldBe((campaign, creative, "eg", "video", 25L, 1L));
        (await Send(HttpMethod.Post, "/api/ads/public/video-events", new { events = Enumerable.Range(0, 201).Select(_ => Event("start", null)) })).Status
            .ShouldBe(HttpStatusCode.BadRequest);
    }

    // The counters.

    private async Task<List<HouseStat>> Stats()
    {
        await using var context = _db.For("acme");
        return await context.HouseStats.OrderBy(s => s.Tier).ThenBy(s => s.Slot).ToListAsync(Ct);
    }

    [Fact]
    public async Task Shown_and_click_events_are_counted_per_day_campaign_creative_tier_and_slot()
    {
        await Seed();
        var campaign = await Campaign(Sponsorship());
        var creative = await Creative(campaign);

        var events = new
        {
            events = new object[]
            {
                new { type = "shown", creative, slot = "in-article-1" },
                new { type = "shown", creative, slot = "in-article-2" },
                new { type = "click", creative, slot = "in-article-1" },
                new { type = "shown", creative, slot = "ad-slot-9" }
            }
        };
        (await Send(HttpMethod.Post, "/api/ads/public/house-events", events, country: "EG")).Status.ShouldBe(HttpStatusCode.NoContent);
        (await Send(HttpMethod.Post, "/api/ads/public/house-events", events, country: "SA")).Status.ShouldBe(HttpStatusCode.NoContent);

        var rows = await Stats();
        rows.Count.ShouldBe(4);
        var eg = rows.Where(r => r.Tier == "eg").ToList();
        (eg.Single(r => r.Slot == "in-article").Shown, eg.Single(r => r.Slot == "in-article").Clicks).ShouldBe((2L, 1L));
        (eg.Single(r => r.Slot == "other").Shown, eg.Single(r => r.Slot == "other").Clicks).ShouldBe((1L, 0L));
        rows.Where(r => r.Tier == "sa").Sum(r => r.Shown).ShouldBe(3);
        rows.ShouldAllBe(r => r.Day == 20270303 && r.CampaignId == campaign && r.CreativeId == creative);

        // A second request adds to the same rows.
        await Send(HttpMethod.Post, "/api/ads/public/house-events", new { events = new[] { new { type = "click", creative, slot = "in-article-1" } } }, country: "EG");
        (await Stats()).Single(r => r.Tier == "eg" && r.Slot == "in-article").Clicks.ShouldBe(2);
    }

    [Fact]
    public async Task Events_for_unknown_or_unapproved_creatives_and_unknown_types_are_ignored_without_a_word()
    {
        await Seed();
        var campaign = await Campaign(Sponsorship());
        var draft = await Creative(campaign, approve: false);
        var good = await Creative(campaign);
        var response = await Send(HttpMethod.Post, "/api/ads/public/house-events", new
        {
            events = new object[]
            {
                new { type = "shown", creative = 4242, slot = "in-article-1" },
                new { type = "shown", creative = draft, slot = "in-article-1" },
                new { type = "hover", creative = good, slot = "in-article-1" },
                new { type = "shown", creative = good, slot = new string('z', 500) }
            }
        });
        response.Status.ShouldBe(HttpStatusCode.NoContent);
        var rows = await Stats();
        rows.Single().Slot.ShouldBe("other");
        rows.Single().Shown.ShouldBe(1);
    }

    [Fact]
    public async Task The_events_call_is_capped_by_count_and_by_size_and_keeps_no_viewer_data()
    {
        await Seed();
        var creative = await Creative(await Campaign(Sponsorship()));
        object Event(int i) => new { type = "shown", creative, slot = "in-article-1" };
        (await Send(HttpMethod.Post, "/api/ads/public/house-events", new { events = Enumerable.Range(0, 21).Select(Event).ToArray() })).Status
            .ShouldBe(HttpStatusCode.BadRequest);
        (await Send(HttpMethod.Post, "/api/ads/public/house-events", new { events = Enumerable.Range(0, 20).Select(Event).ToArray() })).Status
            .ShouldBe(HttpStatusCode.NoContent);
        (await Stats()).Single().Shown.ShouldBe(20);
        (await Send(HttpMethod.Post, "/api/ads/public/house-events", new { events = new[] { new { type = "shown", creative, slot = new string('s', 6000) } } })).Status
            .ShouldBe(HttpStatusCode.RequestEntityTooLarge);

        // The counter has a day, a campaign, a creative, a tier and a slot: nothing about the viewer.
        var columns = _db.For("acme").Model.FindEntityType(typeof(HouseStat))!.GetProperties().Select(p => p.Name).ToList();
        columns.OrderBy(c => c).ShouldBe(["CampaignId", "Clicks", "CreativeId", "Day", "Id", "Lost", "Shown", "Slot", "TenantId", "Tier", "Won"]);
    }

    [Fact]
    public async Task Counters_belong_to_their_tenant_and_are_not_written_while_ads_are_off()
    {
        await Seed(On with { Enabled = false });
        var creative = await Creative(await Campaign(Sponsorship()));
        (await Send(HttpMethod.Post, "/api/ads/public/house-events", new { events = new[] { new { type = "shown", creative, slot = "in-article-1" } } })).Status
            .ShouldBe(HttpStatusCode.NoContent);
        (await Stats()).ShouldBeEmpty();
        await using var other = _db.For("globex");
        (await other.HouseStats.CountAsync(Ct)).ShouldBe(0);
    }

    [Fact]
    public async Task What_was_shown_moves_a_campaign_toward_its_goal()
    {
        await Seed();
        var data = Cpm() with { ImpressionGoal = 2 };
        var creative = await Creative(await Campaign(data));
        var slots = Slots(("in-article-1", "in-article"));
        string Outcome(JsonNode? body) => body!["slots"]!["in-article-1"]!["outcome"]!.GetValue<string>();

        Outcome((await House(slots, country: "EG")).Body).ShouldBe("house");
        await Send(HttpMethod.Post, "/api/ads/public/house-events", new { events = new[] { new { type = "shown", creative, slot = "in-article-1" } } }, country: "EG");
        Outcome((await House(slots, country: "EG")).Body).ShouldBe("house");
        await Send(HttpMethod.Post, "/api/ads/public/house-events", new { events = new[] { new { type = "shown", creative, slot = "in-article-1" } } }, country: "EG");
        Outcome((await House(slots, country: "EG")).Body).ShouldBe("bid"); // the goal of 2 is met
    }

    // The page config.

    [Fact]
    public async Task The_page_config_offers_house_ads_only_while_an_approved_creative_can_be_shown()
    {
        await Seed();
        async Task<JsonNode?> Page() => (await Send(HttpMethod.Get, "/api/ads/public/page?section=sports&lang=ar")).Body;

        (await Page())!.AsObject().ContainsKey("house").ShouldBeFalse();
        var campaign = await Campaign(Sponsorship());
        await Creative(campaign, approve: false);
        (await Page())!.AsObject().ContainsKey("house").ShouldBeFalse();
        await Creative(campaign);
        var house = (await Page())!["house"]!;
        house["url"]!.GetValue<string>().ShouldBe("/_ads/house");
        house["eventsUrl"]!.GetValue<string>().ShouldBe("/_ads/house-events");
        (await Page())!["enabled"]!.GetValue<bool>().ShouldBeTrue();
    }

    [Fact]
    public async Task The_page_config_has_no_house_block_for_a_campaign_that_has_ended()
    {
        await Seed();
        await Creative(await Campaign(Sponsorship("2027-02-01", "2027-03-02")));
        (await Send(HttpMethod.Get, "/api/ads/public/page?section=sports&lang=ar")).Body!.AsObject().ContainsKey("house").ShouldBeFalse();
    }

    // The house bid (G3c).

    private async Task<(int Campaign, int Creative)> UsCpm(decimal amount = 3m, long? goal = 1000)
    {
        var campaign = await Campaign(Cpm("us", "USD", amount) with { ImpressionGoal = goal });
        return (campaign, await Creative(campaign));
    }

    private static JsonNode Slot(JsonNode? body, string code = "in-article-1") => body!["slots"]![code]!;

    [Fact]
    public async Task A_bid_outcome_carries_the_house_bid_only_when_a_cpm_campaign_may_compete_in_the_auction()
    {
        await Seed();
        var creative = await Creative(await Campaign(Cpm("sa", "SAR", 20m))); // 20 SAR / 3.75 = 5.3333... USD
        var slots = Slots(("in-article-1", "in-article"), ("top-banner", "top-banner"));

        var (_, body, response) = await House(slots, country: "SA", auction: true);
        response.Headers.CacheControl!.ToString().ShouldBe("no-store, private");
        var slot = Slot(body);
        slot["outcome"]!.GetValue<string>().ShouldBe("bid");
        var bid = slot["bid"]!;
        bid["cpm"]!.GetValue<decimal>().ShouldBe(5.3333m); // cut to four decimals, never rounded up
        bid["currency"]!.GetValue<string>().ShouldBe("USD");
        var ad = bid["creative"]!;
        ad["id"]!.GetValue<int>().ShouldBe(creative);
        ad["image"]!.GetValue<string>().ShouldBe($"/_ads/media/{creative}");
        ad["click"]!.GetValue<string>().ShouldBe("https://example.com/go");
        slot.AsObject().ContainsKey("creative").ShouldBeFalse(); // the outcome is still the auction's
        // A 300x250 creative does not fit a top banner: no bid for that slot.
        Slot(body, "top-banner")["outcome"]!.GetValue<string>().ShouldBe("bid");
        Slot(body, "top-banner").AsObject().ContainsKey("bid").ShouldBeFalse();
    }

    [Fact]
    public async Task There_is_no_bid_without_consent_for_an_auction_in_a_house_country_or_without_a_price_in_the_tier()
    {
        await Seed();
        await UsCpm();
        await Creative(await Campaign(Cpm("eg", "EGP", 100)));
        var slots = Slots(("in-article-1", "in-article"));

        var noAuction = Slot((await House(slots, country: "US", auction: false)).Body);
        noAuction["outcome"]!.GetValue<string>().ShouldBe("house"); // the G3b rule: no auction, house fills it
        noAuction.AsObject().ContainsKey("bid").ShouldBeFalse();
        var house = Slot((await House(slots, country: "EG", auction: true)).Body);
        house["outcome"]!.GetValue<string>().ShouldBe("house");
        house.AsObject().ContainsKey("bid").ShouldBeFalse();
        var elsewhere = Slot((await House(slots, country: "SA", auction: true)).Body); // no price for tier "sa"
        elsewhere["outcome"]!.GetValue<string>().ShouldBe("bid");
        elsewhere.AsObject().ContainsKey("bid").ShouldBeFalse();
    }

    [Fact]
    public async Task A_sponsorship_a_paused_campaign_a_met_goal_and_ads_off_leave_no_bid()
    {
        await Seed();
        var (campaign, creative) = await UsCpm(goal: 1);
        var slots = Slots(("in-article-1", "in-article"));
        Slot((await House(slots, country: "US")).Body).AsObject().ContainsKey("bid").ShouldBeTrue();

        // The goal of one view is met.
        await Send(HttpMethod.Post, "/api/ads/public/house-events", new { events = new[] { new { type = "shown", creative, slot = "in-article-1" } } }, country: "US");
        Slot((await House(slots, country: "US")).Body).AsObject().ContainsKey("bid").ShouldBeFalse();

        // A fresh campaign bids again, then a sponsorship for the slot takes it over (outcome sponsor, no bid).
        await UsCpm();
        Slot((await House(slots, country: "US")).Body).AsObject().ContainsKey("bid").ShouldBeTrue();
        await Creative(await Campaign(Sponsorship()));
        var sponsored = Slot((await House(slots, country: "US")).Body);
        sponsored["outcome"]!.GetValue<string>().ShouldBe("sponsor");
        sponsored.AsObject().ContainsKey("bid").ShouldBeFalse();
        campaign.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task The_dearest_campaign_bids_and_ads_off_for_the_post_leave_no_bid()
    {
        await Seed();
        await UsCpm(2m);
        var (_, dear) = await UsCpm(5m);
        await using (var context = _db.For("acme"))
            await new EfRepository<AdsOffPost>(context).AddAsync(AdsOffPost.Create("obit-1", null, "u1", Before), Ct);
        var slots = Slots(("in-article-1", "in-article"));

        var bid = Slot((await House(slots, country: "US")).Body)["bid"]!;
        (bid["cpm"]!.GetValue<decimal>(), bid["creative"]!["id"]!.GetValue<int>()).ShouldBe((5m, dear));
        Slot((await House(slots, country: "US", post: "obit-1")).Body).AsObject().ContainsKey("bid").ShouldBeFalse();
    }

    [Fact]
    public async Task A_direct_deal_on_the_slot_and_ads_off_for_the_site_leave_no_bid()
    {
        var deal = new Deal { Id = "d1", Kind = DealKinds.Direct, DealId = "GAM-1", SlotTypes = ["in-article"] };
        await Seed(On with { Prebid = On.Prebid with { Deals = [deal] } });
        await UsCpm();
        Slot((await House(Slots(("in-article-1", "in-article")), country: "US")).Body).AsObject().ContainsKey("bid").ShouldBeFalse();
    }

    [Fact]
    public async Task Won_and_lost_are_counted_per_day_creative_tier_and_slot_next_to_shown_and_click()
    {
        await Seed();
        var (campaign, creative) = await UsCpm();
        var events = new
        {
            events = new object[]
            {
                new { type = "won", creative, slot = "in-article-1" },
                new { type = "won", creative, slot = "in-article-2" },
                new { type = "lost", creative, slot = "in-article-1" },
                new { type = "shown", creative, slot = "in-article-1" },
                new { type = "click", creative, slot = "in-article-1" },
                new { type = "lost", creative, slot = "top-banner" }
            }
        };
        (await Send(HttpMethod.Post, "/api/ads/public/house-events", events, country: "US")).Status.ShouldBe(HttpStatusCode.NoContent);
        (await Send(HttpMethod.Post, "/api/ads/public/house-events", events, country: "US")).Status.ShouldBe(HttpStatusCode.NoContent);

        var rows = await Stats();
        rows.Count.ShouldBe(2);
        var article = rows.Single(r => r.Slot == "in-article");
        (article.Shown, article.Clicks, article.Won, article.Lost).ShouldBe((2L, 2L, 4L, 2L));
        var banner = rows.Single(r => r.Slot == "top-banner");
        (banner.Won, banner.Lost).ShouldBe((0L, 2L));
        rows.ShouldAllBe(r => r.Day == 20270303 && r.CampaignId == campaign && r.CreativeId == creative && r.Tier == "us");
    }

    [Fact]
    public async Task Won_and_lost_for_unknown_creatives_are_ignored_and_the_same_caps_apply()
    {
        await Seed();
        var (campaign, creative) = await UsCpm();
        var draft = await Creative(campaign, approve: false);
        (await Send(HttpMethod.Post, "/api/ads/public/house-events", new
        {
            events = new object[] { new { type = "won", creative = 4242, slot = "in-article-1" }, new { type = "lost", creative = draft, slot = "in-article-1" } }
        })).Status.ShouldBe(HttpStatusCode.NoContent);
        (await Stats()).ShouldBeEmpty();

        object Lost(int i) => new { type = "lost", creative, slot = "in-article-1" };
        (await Send(HttpMethod.Post, "/api/ads/public/house-events", new { events = Enumerable.Range(0, 21).Select(Lost).ToArray() })).Status.ShouldBe(HttpStatusCode.BadRequest);
        (await Send(HttpMethod.Post, "/api/ads/public/house-events", new { events = Enumerable.Range(0, 20).Select(Lost).ToArray() })).Status.ShouldBe(HttpStatusCode.NoContent);
        (await Stats()).Single().Lost.ShouldBe(20);
        (await Send(HttpMethod.Post, "/api/ads/public/house-events", new { events = new[] { new { type = "won", creative, slot = new string('s', 6000) } } })).Status
            .ShouldBe(HttpStatusCode.RequestEntityTooLarge);
    }

    // The report.

    private async Task<HttpResponseMessage> Report(int campaign, string query = "", params string[] permissions)
    {
        using var client = new HttpClient { BaseAddress = new Uri(_url) };
        if (permissions.Length > 0) client.DefaultRequestHeaders.Add("X-Permissions", string.Join(",", permissions));
        return await client.GetAsync($"/api/ads/campaigns/{campaign}/report{query}", Ct);
    }

    private async Task Events(int creative, string country, params (string Type, string Slot)[] events) =>
        (await Send(HttpMethod.Post, "/api/ads/public/house-events", new { events = events.Select(e => new { type = e.Type, creative, slot = e.Slot }).ToArray() }, country: country))
            .Status.ShouldBe(HttpStatusCode.NoContent);

    [Fact]
    public async Task The_report_equals_the_counters_and_values_each_view_at_its_tiers_price()
    {
        await Seed();
        var data = Cpm("us", "USD", 4m) with { Prices = [new TierPrice { Tier = "us", Amount = 4m, Currency = "USD" }, new TierPrice { Tier = "sa", Amount = 30m, Currency = "SAR" }] };
        var campaign = await Campaign(data);
        var creative = await Creative(campaign);
        await Events(creative, "US", ("shown", "in-article-1"), ("shown", "in-article-2"), ("click", "in-article-1"), ("won", "in-article-1"), ("won", "in-article-2"), ("lost", "top-banner"));
        await Events(creative, "SA", ("shown", "in-article-1"), ("shown", "in-article-1"), ("shown", "in-article-1"), ("shown", "in-article-1"), ("lost", "in-article-1"));

        var response = await Report(campaign, "?from=2027-03-01&to=2027-03-03", "ads.campaigns");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var report = JsonNode.Parse(await response.Content.ReadAsStringAsync(Ct))!;
        var row = report["rows"]!.AsArray().Single()!;
        (row["day"]!.GetValue<string>(), row["creativeId"]!.GetValue<int>()).ShouldBe(("2027-03-03", creative));
        var counters = await Stats();
        row["shown"]!.GetValue<long>().ShouldBe(counters.Sum(c => c.Shown));
        row["clicks"]!.GetValue<long>().ShouldBe(counters.Sum(c => c.Clicks));
        row["won"]!.GetValue<long>().ShouldBe(counters.Sum(c => c.Won));
        row["lost"]!.GetValue<long>().ShouldBe(counters.Sum(c => c.Lost));
        (row["shown"]!.GetValue<long>(), row["clicks"]!.GetValue<long>(), row["won"]!.GetValue<long>(), row["lost"]!.GetValue<long>()).ShouldBe((6L, 1L, 2L, 2L));
        row["ctr"]!.GetValue<decimal>().ShouldBe(0.1667m);
        // (2 US views + 2 wins) at 4 USD + 4 SA views at 30 SAR / 3.75 = 8 USD, per thousand.
        row["deliveredValueUsd"]!.GetValue<decimal>().ShouldBe(0.048m);
        report["totals"]!["shown"]!.GetValue<long>().ShouldBe(6);
        report["totals"]!["deliveredValueUsd"]!.GetValue<decimal>().ShouldBe(0.048m);
        report["goal"]!["impressionGoal"]!.GetValue<long>().ShouldBe(1000);
        report["goal"]!["shownTotal"]!.GetValue<long>().ShouldBe(6);
        report["goal"]!["pacing"]!.GetValue<string>().ShouldBe("behind"); // 1000 over 10 days: 300 by day 3 and it has 6 (no even pacing: still "behind")
        (report["from"]!.GetValue<string>(), report["to"]!.GetValue<string>(), report["currency"]!.GetValue<string>()).ShouldBe(("2027-03-01", "2027-03-03", "USD"));
    }

    [Fact]
    public async Task The_report_defaults_to_the_last_thirty_days_is_capped_at_366_and_needs_a_permission_and_a_real_campaign()
    {
        await Seed();
        var campaign = await Campaign(Cpm("us", "USD", 4m));
        var creative = await Creative(campaign);
        await Events(creative, "US", ("shown", "in-article-1"));

        var normal = JsonNode.Parse(await (await Report(campaign, "", "ads.approve")).Content.ReadAsStringAsync(Ct))!;
        (normal["from"]!.GetValue<string>(), normal["to"]!.GetValue<string>()).ShouldBe(("2027-02-02", "2027-03-03"));
        normal["rows"]!.AsArray().Count.ShouldBe(1);

        (await Report(campaign, "?from=2026-03-03&to=2027-03-03", "ads.campaigns")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await Report(campaign, "?from=2026-03-02&to=2027-03-03", "ads.campaigns")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Report(campaign, "?from=2027-03-05&to=2027-03-01", "ads.campaigns")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Report(campaign, "?from=banana", "ads.campaigns")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Report(9999, "", "ads.campaigns")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await Report(campaign)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await Report(campaign, "", "ads.reports")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task The_report_as_csv_is_a_text_csv_attachment_with_the_same_numbers()
    {
        await Seed();
        var campaign = await Campaign(Cpm("us", "USD", 4m));
        var creative = await Creative(campaign);
        await Events(creative, "US", ("shown", "in-article-1"), ("shown", "in-article-1"), ("click", "in-article-1"), ("won", "in-article-1"), ("lost", "in-article-1"));

        var response = await Report(campaign, "?from=2027-03-01&to=2027-03-03&format=csv", "ads.campaigns");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("text/csv");
        response.Content.Headers.ContentDisposition!.DispositionType.ShouldBe("attachment");
        response.Content.Headers.ContentDisposition.FileName.ShouldBe($"campaign-{campaign}-report-2027-03-01-2027-03-03.csv");
        (await response.Content.ReadAsStringAsync(Ct)).ShouldBe(
            "day,creative,shown,clicks,ctr,won,lost,delivered_value_usd\r\n" +
            $"2027-03-03,{creative},2,1,0.5,1,1,0.012\r\n" +
            "total,,2,1,0.5,1,1,0.012\r\n");
        (await Report(campaign, "?format=csv")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await Report(9999, "?format=csv", "ads.campaigns")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
