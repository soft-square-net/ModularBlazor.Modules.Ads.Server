using ModularBlazor.Modules.Ads.Server.Core.AdsOff;
using ModularBlazor.Modules.Ads.Server.Core.Pages;
using ModularBlazor.Modules.Ads.Server.Core.Settings;
using ModularBlazor.Modules.Ads.Server.IntegrationTests.Data;
using ModularBlazor.Modules.Ads.Server.UseCases;
using ModularBlazor.Modules.Ads.Server.UseCases.Placement;
using ModularBlazor.Modules.Ads.Server.UseCases.Public;
using ModularBlazor.Modules.Ads.Server.UseCases.Settings;
using Shouldly;
using soft.square.net.WebApi.Data;
using Xunit;

namespace ModularBlazor.Modules.Ads.Server.IntegrationTests.Placement;

/// <summary>The public page and the slot-type list read the saved settings of the tenant, through the real handlers.</summary>
public class PlacementTests : IDisposable
{
    private readonly AdsDatabase _db = new();
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);
    private CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _db.Dispose();

    private static AdsSettings On => AdsSettings.Starter() with
    {
        Enabled = true, GamNetworkCode = "1234567", AdSensePublisherId = "ca-pub-1234567890123456"
    };

    private async Task SaveAsync(string tenant, AdsSettings settings)
    {
        await using var context = _db.For(tenant);
        await new EfRepository<AdsPolicy>(context).AddAsync(AdsPolicy.Create(settings, "u1", Now, null), Ct);
    }

    private async Task<Ardalis.Result.Result<PageConfig>> PageAsync(string tenant, string? post = "p1", params string[]? placed)
    {
        await using var context = _db.For(tenant);
        var handlers = new PublicHandlers(new AdsSettingsReader(new EfRepository<AdsPolicy>(context)), new EfRepository<AdsOffPost>(context), TimeProvider.System);
        return await handlers.Handle(new GetPageConfigQuery(post, "sports", "ar", placed), Ct);
    }

    [Fact]
    public async Task A_page_with_placed_slots_reads_the_tenants_settings()
    {
        await SaveAsync("acme", On);
        var page = await PageAsync("acme", "p1", "top-banner@ad-slot-3", "rail@ad-slot-4", "in-article@ad-slot-5~4");
        page.IsSuccess.ShouldBeTrue();
        page.Value.Slots.Select(s => s.Id).ShouldBe(["mobile-anchor", "ad-slot-3", "ad-slot-4", "ad-slot-5"]);
        page.Value.Slots.Single(s => s.Id == "ad-slot-5").After.ShouldBe(4);
        page.Value.Rejected.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_page_without_placed_is_what_it_was()
    {
        await SaveAsync("acme", On);
        (await PageAsync("acme")).Value.Slots.Select(s => s.Id)
            .ShouldBe(["top-banner", "in-article-1", "in-article-2", "in-article-3", "mobile-anchor"]);
    }

    [Theory]
    [InlineData("nonsense")]
    [InlineData("a@b~0")]
    [InlineData("a@b~51")]
    [InlineData("a b@c")]
    public async Task A_malformed_placed_value_is_a_bad_request(string value)
    {
        await SaveAsync("acme", On);
        (await PageAsync("acme", "p1", value)).Status.ShouldBe(Ardalis.Result.ResultStatus.Invalid);
    }

    [Fact]
    public async Task More_than_twelve_placed_values_are_a_bad_request_and_twelve_are_fine()
    {
        await SaveAsync("acme", On with { Placement = new PlacementPolicy { MaxPlacedPerPage = 12 } });
        string[] Many(int n) => [.. Enumerable.Range(1, n).Select(i => $"between@b{i}")];
        (await PageAsync("acme", "p1", Many(13))).Status.ShouldBe(Ardalis.Result.ResultStatus.Invalid);
        var ok = await PageAsync("acme", "p1", Many(12));
        ok.Value.Slots.Count(s => s.Placed == true).ShouldBe(12);
    }

    [Fact]
    public async Task Ads_off_for_the_post_and_section_off_are_still_no_ads_with_placed_slots()
    {
        await SaveAsync("acme", On with { Sections = [.. On.Sections, new SectionRule { Section = "sports", Off = true }] });
        var off = await PageAsync("acme", "p1", "rail@r1");
        off.Status.ShouldBe(Ardalis.Result.ResultStatus.NotFound);
        off.Errors.Single().ShouldStartWith(PublicHandlers.NoAdsPrefix);

        await SaveAsync("globex", On);
        await using (var context = _db.For("globex"))
            await new EfRepository<AdsOffPost>(context).AddAsync(AdsOffPost.Create("p1", null, "u1", Now), Ct);
        var post = await PageAsync("globex", "p1", "rail@r1");
        post.Status.ShouldBe(Ardalis.Result.ResultStatus.NotFound);
        post.Errors.Single().ShouldContain("post");
    }

    [Fact]
    public async Task The_slot_types_list_has_every_type_with_placeable_and_the_limits()
    {
        var settings = On with
        {
            Placement = new PlacementPolicy { MaxPlacedPerPage = 4 },
            Slots = [.. On.Slots.Select(s => s.Code == "between" ? s with { Placeable = false } : s)]
        };
        await SaveAsync("acme", settings);
        await using var context = _db.For("acme");
        var result = await new PlacementHandlers(new AdsSettingsReader(new EfRepository<AdsPolicy>(context)))
            .Handle(new ListPlacementSlotTypesQuery(), Ct);
        result.Value.SlotTypes.Select(t => (t.Code, t.Kind, t.Placeable)).ShouldBe([
            ("top-banner", "top-banner", true), ("in-article", "in-article", true), ("mobile-anchor", "mobile-anchor", true),
            ("rail", "rail", true), ("between", "between", false)]);
        var rail = result.Value.SlotTypes.Single(t => t.Code == "rail");
        rail.Reserve.ShouldBe(new Reserve(0, 600));
        rail.Sizes.Single().Sizes.Select(z => z).ShouldBe([[300, 250], [300, 600]]);
        rail.AdUnit.ShouldBe("{section}/rail");
        result.Value.Policy.MaxPerPage.ShouldBe(4);
        result.Value.Policy.Kinds.ShouldBe(new Dictionary<string, int> { ["top-banner"] = 1, ["mobile-anchor"] = 1, ["rail"] = 1 });
    }

    [Fact]
    public async Task Before_the_first_save_the_slot_types_are_the_starters()
    {
        await using var context = _db.For("acme");
        var result = await new PlacementHandlers(new AdsSettingsReader(new EfRepository<AdsPolicy>(context)))
            .Handle(new ListPlacementSlotTypesQuery(), Ct);
        result.Value.SlotTypes.Count.ShouldBe(5);
    }

    [Fact]
    public void The_place_permission_is_declared_and_no_other_permission_is_renamed()
    {
        AdsPermissions.Place.ShouldBe("ads.place");
        AdsPermissions.All.Select(p => p.Name).ShouldBe(["ads.settings", "ads.posts", "ads.reports", "ads.place", "ads.campaigns", "ads.approve"]);
    }
}
