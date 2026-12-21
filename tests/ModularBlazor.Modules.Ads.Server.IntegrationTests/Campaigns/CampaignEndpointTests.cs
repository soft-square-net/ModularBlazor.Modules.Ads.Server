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
using ModularBlazor.Modules.Ads.Server.Infrastructure.Data;
using ModularBlazor.Modules.Ads.Server.IntegrationTests.Data;
using ModularBlazor.Modules.Ads.Server.UseCases.Settings;
using ModularBlazor.Modules.Ads.Server.Web;
using ModularBlazor.Modules.Ads.Server.Web.Configurations;
using Shouldly;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.SharedKernel;
using Xunit;

namespace ModularBlazor.Modules.Ads.Server.IntegrationTests.Campaigns;

/// <summary>
/// The house campaign endpoints over HTTP, with the module's real routes, handlers and mappings on SQLite. The host's
/// parts are stood in for: the caller and their permissions come from the <c>X-Permissions</c> header.
/// </summary>
public sealed class CampaignEndpointTests : IAsyncLifetime
{
    private const string Editor = "ads.campaigns";
    private const string Approver = "ads.approve";

    private readonly AdsDatabase _db = new();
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
        builder.Services.AddScoped<IAccessScopes>(sp =>
        {
            var access = NSubstitute.Substitute.For<IAccessScopes>();
            access.UserId.Returns(sp.GetRequiredService<IHttpContextAccessor>().HttpContext!.User.FindFirstValue("sub"));
            return access;
        });
        builder.Services.AddScoped(_ => _db.For("acme"));
        builder.Services.AddScoped<DbContext>(sp => sp.GetRequiredService<AdsDbContext>());
        builder.Services.AddScoped(typeof(IRepository<>), typeof(EfRepository<>));
        builder.Services.AddScoped(typeof(IReadRepository<>), typeof(EfRepository<>));
        builder.Services.AddScoped<IAdsSettingsHistory, AdsSettingsHistory>();
        builder.Services.AddScoped<AdsSettingsReader>();
        builder.Services.AddSingleton(TimeProvider.System);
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

    private HttpClient As(params string[] permissions)
    {
        var client = new HttpClient { BaseAddress = new Uri(_url) };
        if (permissions.Length > 0) client.DefaultRequestHeaders.Add("X-Permissions", string.Join(",", permissions));
        return client;
    }

    private async Task<(HttpStatusCode Status, JsonNode? Body)> Send(HttpMethod method, string path, object? body, params string[] permissions)
    {
        using var client = As(permissions);
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body) };
        using var response = await client.SendAsync(request, Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);
        return (response.StatusCode, text.Length > 0 ? JsonNode.Parse(text) : null);
    }

    private async Task<int> Advertiser()
    {
        var (status, body) = await Send(HttpMethod.Post, "/api/ads/advertisers", new { name = "Tamr Co" }, Editor);
        status.ShouldBe(HttpStatusCode.Created);
        return body!["id"]!.GetValue<int>();
    }

    private static object Sponsorship(int advertiser, string name, string from = "2027-03-01", string to = "2027-03-07", string status = "active") => new
    {
        advertiserId = advertiser, name, pricing = "sponsorship", from, to, flatPrice = 5000, flatCurrency = "SAR", status,
        targeting = new { slotTypes = new[] { "top-banner" } }
    };

    private static readonly object Picture = new
    {
        kind = "image", width = 300, height = 250, alt = "Dates", imageUrl = "/api/storage/public/acme/1/dates.png",
        clickUrl = "https://example.com"
    };

    [Fact]
    public async Task A_creative_is_approved_by_an_approver_only_and_an_edit_returns_it_to_draft()
    {
        var advertiser = await Advertiser();
        var (status, campaign) = await Send(HttpMethod.Post, "/api/ads/campaigns", new
        {
            advertiserId = advertiser, name = "Dates", from = "2027-02-01", to = "2027-02-28",
            prices = new[] { new { tier = "eg", amount = 25, currency = "EGP" } }
        }, Editor);
        status.ShouldBe(HttpStatusCode.Created);
        var id = campaign!["id"]!.GetValue<int>();

        var (created, creative) = await Send(HttpMethod.Post, $"/api/ads/campaigns/{id}/creatives", Picture, Editor);
        created.ShouldBe(HttpStatusCode.Created);
        creative!["status"]!.GetValue<string>().ShouldBe("draft");
        var ad = creative["id"]!.GetValue<int>();

        (await Send(HttpMethod.Post, $"/api/ads/creatives/{ad}/approve", new { basedOn = 1 }, Editor)).Status.ShouldBe(HttpStatusCode.Forbidden);
        var approved = await Send(HttpMethod.Post, $"/api/ads/creatives/{ad}/approve", new { basedOn = 1 }, Approver);
        approved.Status.ShouldBe(HttpStatusCode.OK);
        approved.Body!["status"]!.GetValue<string>().ShouldBe("approved");

        // An approver reads campaigns but does not change them.
        var seen = await Send(HttpMethod.Get, $"/api/ads/campaigns/{id}", null, Approver);
        seen.Body!["campaign"]!["approved"]!.GetValue<int>().ShouldBe(1);
        (await Send(HttpMethod.Put, $"/api/ads/creatives/{ad}", new { basedOn = 2, creative = Picture }, Approver)).Status.ShouldBe(HttpStatusCode.Forbidden);

        var edited = await Send(HttpMethod.Put, $"/api/ads/creatives/{ad}", new
        {
            basedOn = 2,
            creative = new { kind = "image", width = 300, height = 250, alt = "Dates", imageUrl = "https://cdn.example.com/b.png", clickUrl = "https://example.com" }
        }, Editor);
        edited.Body!["status"]!.GetValue<string>().ShouldBe("draft");

        // What the approver saw is gone: the old version cannot be approved.
        (await Send(HttpMethod.Post, $"/api/ads/creatives/{ad}/approve", new { basedOn = 2 }, Approver)).Status.ShouldBe(HttpStatusCode.Conflict);
        var rejected = await Send(HttpMethod.Post, $"/api/ads/creatives/{ad}/reject", new { basedOn = 3, reason = "old logo" }, Approver);
        rejected.Body!["rejectReason"]!.GetValue<string>().ShouldBe("old logo");

        var history = await Send(HttpMethod.Get, $"/api/ads/changes?kind=creative&entityId={ad}", null, Editor);
        history.Body!["items"]!.AsArray().Select(c => c!["action"]!.GetValue<string>()).ShouldBe(["rejected", "changed", "approved", "created"]);
    }

    [Fact]
    public async Task A_second_sponsorship_of_booked_days_is_refused_until_the_first_is_cancelled()
    {
        var advertiser = await Advertiser();
        var first = await Send(HttpMethod.Post, "/api/ads/campaigns", Sponsorship(advertiser, "First"), Editor);
        first.Status.ShouldBe(HttpStatusCode.Created);

        var clash = await Send(HttpMethod.Post, "/api/ads/campaigns", Sponsorship(advertiser, "Second", "2027-03-07", "2027-03-10"), Editor);
        clash.Status.ShouldBe(HttpStatusCode.Conflict);
        clash.Body!["detail"]!.GetValue<string>().ShouldContain("First (2027-03-01 – 2027-03-07)");

        var after = await Send(HttpMethod.Post, "/api/ads/campaigns", Sponsorship(advertiser, "Second", "2027-03-08", "2027-03-10"), Editor);
        after.Status.ShouldBe(HttpStatusCode.Created);
        var second = after.Body!["id"]!.GetValue<int>();

        // Moving it onto the first one's days is refused too; saving its own days again is not a clash with itself.
        (await Send(HttpMethod.Put, $"/api/ads/campaigns/{second}", new { basedOn = 1, campaign = Sponsorship(advertiser, "Second") }, Editor))
            .Status.ShouldBe(HttpStatusCode.Conflict);
        (await Send(HttpMethod.Put, $"/api/ads/campaigns/{second}", new { basedOn = 1, campaign = Sponsorship(advertiser, "Second", "2027-03-08", "2027-03-10") }, Editor))
            .Status.ShouldBe(HttpStatusCode.OK);

        var id = first.Body!["id"]!.GetValue<int>();
        (await Send(HttpMethod.Put, $"/api/ads/campaigns/{id}", new { basedOn = 1, campaign = Sponsorship(advertiser, "First", status: "cancelled") }, Editor))
            .Status.ShouldBe(HttpStatusCode.OK);
        (await Send(HttpMethod.Post, "/api/ads/campaigns", Sponsorship(advertiser, "Third"), Editor)).Status.ShouldBe(HttpStatusCode.Created);
        // The cancelled one cannot come back over the new booking.
        (await Send(HttpMethod.Put, $"/api/ads/campaigns/{id}", new { basedOn = 2, campaign = Sponsorship(advertiser, "First") }, Editor))
            .Status.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Bad_input_is_400_a_stale_save_409_and_strangers_are_turned_away()
    {
        var advertiser = await Advertiser();
        (await Send(HttpMethod.Get, "/api/ads/advertisers", null)).Status.ShouldBe(HttpStatusCode.Unauthorized);
        (await Send(HttpMethod.Get, "/api/ads/advertisers", null, "ads.settings")).Status.ShouldBe(HttpStatusCode.Forbidden);
        (await Send(HttpMethod.Post, "/api/ads/advertisers", new { name = "X" }, Approver)).Status.ShouldBe(HttpStatusCode.Forbidden);

        var bad = await Send(HttpMethod.Post, "/api/ads/campaigns", new { advertiserId = advertiser, name = "", from = "2027-01-02", to = "2027-01-01" }, Editor);
        bad.Status.ShouldBe(HttpStatusCode.BadRequest);
        bad.Body!["detail"]!.GetValue<string>().ShouldContain("needs a name");
        (await Send(HttpMethod.Post, "/api/ads/campaigns", Sponsorship(999, "Nobody's"), Editor)).Status.ShouldBe(HttpStatusCode.BadRequest);
        (await Send(HttpMethod.Post, "/api/ads/campaigns/999/creatives", Picture, Editor)).Status.ShouldBe(HttpStatusCode.NotFound);

        (await Send(HttpMethod.Put, $"/api/ads/advertisers/{advertiser}", new { basedOn = 1, advertiser = new { name = "Tamr", status = "paused" } }, Editor))
            .Status.ShouldBe(HttpStatusCode.OK);
        (await Send(HttpMethod.Put, $"/api/ads/advertisers/{advertiser}", new { basedOn = 1, advertiser = new { name = "Other" } }, Editor))
            .Status.ShouldBe(HttpStatusCode.Conflict);
        var list = await Send(HttpMethod.Get, "/api/ads/advertisers", null, Editor);
        list.Body!["items"]![0]!["advertiser"]!["status"]!.GetValue<string>().ShouldBe("paused");

        var options = await Send(HttpMethod.Get, "/api/ads/campaigns/options", null, Editor);
        options.Body!["tiers"]!.AsArray().Single(t => t!["code"]!.GetValue<string>() == "sa")!["currency"]!.GetValue<string>().ShouldBe("SAR");
        (await Send(HttpMethod.Get, "/api/ads/campaigns", null, Editor)).Body!["total"]!.GetValue<int>().ShouldBe(0);
    }

    private sealed class HeaderAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("X-Permissions", out var permissions)) return Task.FromResult(AuthenticateResult.NoResult());
            var claims = permissions.ToString().Split(',').Select(p => new Claim("permission", p)).Append(new Claim("sub", "u1"));
            var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(user, "test")));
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
}
