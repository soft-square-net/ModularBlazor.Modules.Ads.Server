using ModularBlazor.Modules.Ads.Server.Core.Pages;
using ModularBlazor.Modules.Ads.Server.Core.Settings;
using Shouldly;
using Xunit;

namespace ModularBlazor.Modules.Ads.Server.UnitTests.Core;

public class AdsSettingsTests
{
    [Fact]
    public void The_starter_settings_are_valid_and_off()
    {
        var starter = AdsSettings.Starter();
        starter.Validate().ShouldBeEmpty();
        starter.Enabled.ShouldBeFalse();
        starter.Tiers.Select(t => t.Code).ShouldBe(["sa", "kw", "ae", "eg", "us", "gulf", "eu", "row"]);
        starter.HouseAlwaysWinsCountries.ShouldBe(["EG"]);
    }

    [Fact]
    public void Ads_on_needs_a_network_and_for_googles_consent_tool_a_publisher()
    {
        var problems = (AdsSettings.Starter() with { Enabled = true }).Validate();
        problems.ShouldContain(p => p.Contains("GAM network code"));
        problems.ShouldContain(p => p.Contains("publisher id"));
        (AdsSettings.Starter() with { Enabled = true, GamNetworkCode = "1234567", AdSensePublisherId = "ca-pub-1234567890123456" })
            .Validate().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("12ab")]
    [InlineData("")]
    public void A_network_code_is_digits(string code) =>
        (AdsSettings.Starter() with { GamNetworkCode = code }).Validate().Count.ShouldBe(code == "" ? 0 : 1);

    [Fact]
    public void A_country_belongs_to_one_tier_only()
    {
        var starter = AdsSettings.Starter();
        var broken = starter with { Tiers = [.. starter.Tiers, new CountryTier { Code = "x", Name = "X", Countries = ["SA"] }] };
        broken.Validate().ShouldContain(p => p.Contains("'SA'"));
    }

    [Fact]
    public void Floors_name_a_known_tier_and_a_sane_price()
    {
        var starter = AdsSettings.Starter();
        var broken = starter with
        {
            Floors =
            [
                new FloorRule { Tier = "nowhere", CpmUsd = 1 },
                new FloorRule { Tier = "eg", CpmUsd = -1 },
                new FloorRule { Tier = "eg", Format = FloorFormats.Video, CpmUsd = 1.234m },
                new FloorRule { Tier = "eg", Size = "big", CpmUsd = 1 }
            ]
        };
        var problems = broken.Validate();
        problems.ShouldContain(p => p.Contains("unknown tier"));
        problems.ShouldContain(p => p.Contains("0–1000"));
        problems.ShouldContain(p => p.Contains("two decimals"));
        problems.ShouldContain(p => p.Contains("300x250"));
    }

    [Fact]
    public void Section_rules_name_known_slot_types()
    {
        var starter = AdsSettings.Starter();
        (starter with { Sections = [new SectionRule { Section = "12", Slots = ["sidebar"] }] })
            .Validate().ShouldContain(p => p.Contains("unknown slot type 'sidebar'"));
    }

    [Theory]
    [InlineData("SA", "sa")]
    [InlineData("eg", "eg")]
    [InlineData("QA", "gulf")]
    [InlineData("BR", "row")]
    [InlineData(null, "row")]
    public void Countries_fall_in_their_tier_or_the_default(string? country, string tier) =>
        AdsSettings.Starter().TierOf(country).ShouldBe(tier);

    [Fact]
    public void A_section_without_its_own_rule_uses_the_default_rule()
    {
        var starter = AdsSettings.Starter() with
        {
            Sections = [new SectionRule { Section = "*", Slots = ["top-banner"] }, new SectionRule { Section = "obits", Off = true }]
        };
        starter.RuleFor("sports")!.Section.ShouldBe("*");
        starter.RuleFor("obits")!.Off.ShouldBeTrue();
    }

    [Fact]
    public void Settings_survive_their_json()
    {
        var starter = AdsSettings.Starter();
        var read = AdsSettingsJson.Read(AdsSettingsJson.Write(starter));
        AdsSettingsJson.Write(read).ShouldBe(AdsSettingsJson.Write(starter));
        AdsSettingsJson.Write(starter).ShouldContain("إعلان");
    }
}

public class AdsPolicyTests
{
    private static readonly DateTimeOffset Now = TestClock.Start;

    [Fact]
    public void Each_save_is_the_next_version_and_keeps_its_document()
    {
        var policy = AdsPolicy.Create(AdsSettings.Starter(), "u1", Now, "first");
        policy.Version.ShouldBe(1);
        var second = policy.Save(1, AdsSettings.Starter() with { GamNetworkCode = "42" }, "u2", Now.AddHours(1), null);
        second.Number.ShouldBe(2);
        policy.Read().GamNetworkCode.ShouldBe("42");
        policy.Versions.Select(v => v.Number).ShouldBe([1, 2]);
    }

    [Fact]
    public void A_save_based_on_an_old_version_is_refused()
    {
        var policy = AdsPolicy.Create(AdsSettings.Starter(), "u1", Now, null);
        Should.Throw<DomainException>(() => policy.Save(0, AdsSettings.Starter(), "u2", Now, null)).Message.ShouldContain("version 0");
    }

    [Fact]
    public void Invalid_settings_are_never_saved() =>
        Should.Throw<DomainException>(() => AdsPolicy.Create(AdsSettings.Starter() with { DefaultTier = "mars" }, "u1", Now, null));
}

public class PlacementSettingsTests
{
    [Fact]
    public void The_starter_has_every_kind_and_is_valid_with_ads_on()
    {
        var starter = AdsSettings.Starter();
        starter.Slots.Select(s => s.Kind).ShouldBe(["top-banner", "in-article", "mobile-anchor", "rail", "between", "video", "video-overlay"]);
        starter.Slots.ShouldAllBe(s => s.Placeable == !SlotKinds.InVideo.Contains(s.Kind)); // a design places page slots only
        starter.Placement.MaxPlacedPerPage.ShouldBe(6);
        starter.Validate().ShouldBeEmpty();
        starter.Sections.Single().Slots.ShouldBe(["top-banner", "in-article", "mobile-anchor"]);
    }

    [Fact]
    public void A_document_saved_before_placement_loads_with_placeable_slots_and_the_default_limit()
    {
        const string old = """
            {"enabled":true,"gamNetworkCode":"1","slots":[{"code":"top-banner","kind":"top-banner","adUnit":"{section}/top",
            "sizes":[{"minWidth":0,"sizes":[{"width":320,"height":50}]}],"reserve":{"mobile":100,"desktop":250}}],
            "sections":[{"section":"*","slots":["top-banner"]}]}
            """;
        var settings = AdsSettingsJson.Read(old);
        settings.Slots.Single().Placeable.ShouldBeTrue();
        settings.Placement.MaxPlacedPerPage.ShouldBe(6);
        // and the page is what it was: the old kinds only
        PageConfigBuilder.Build(settings with { AdSensePublisherId = "ca-pub-1234567890123456" }, null, null, "ar", false).Config!
            .Slots.Select(s => s.Id).ShouldBe(["top-banner"]);
    }

    [Fact]
    public void Placeable_and_the_policy_survive_a_save_and_read()
    {
        var starter = AdsSettings.Starter();
        var changed = starter with
        {
            Placement = new PlacementPolicy { MaxPlacedPerPage = 3 },
            Slots = [.. starter.Slots.Select(s => s.Code == "rail" ? s with { Placeable = false } : s)]
        };
        var back = AdsSettingsJson.Read(AdsSettingsJson.Write(changed));
        back.Placement.MaxPlacedPerPage.ShouldBe(3);
        back.Slots.Single(s => s.Code == "rail").Placeable.ShouldBeFalse();
    }

    [Theory]
    [InlineData(-1, false)] [InlineData(0, true)] [InlineData(12, true)] [InlineData(13, false)]
    public void The_placed_limit_is_zero_to_twelve(int max, bool valid) =>
        (AdsSettings.Starter() with { Placement = new PlacementPolicy { MaxPlacedPerPage = max } }).Validate().Count.ShouldBe(valid ? 0 : 1);

    [Fact]
    public void A_slot_type_may_be_a_rail_or_between()
    {
        var starter = AdsSettings.Starter();
        (starter with { Slots = [.. starter.Slots, new SlotType { Code = "rail-2", Kind = "sidebar", AdUnit = "x", Sizes = [new SizeSet(0, [new(1, 1)])] }] })
            .Validate().ShouldContain(e => e.Contains("kind is one of"));
    }
}

internal static class RefreshTestExtensions
{
    public static T2 Let<T, T2>(this T value, Func<T, T2> f) => f(value);
}

public class RefreshSettingsTests
{
    private static AdsSettings On => AdsSettings.Starter() with
    {
        Enabled = true, GamNetworkCode = "1234567", AdSensePublisherId = "ca-pub-1234567890123456"
    };

    private static AdsSettings WithRefresh(bool enabled, params string[] refreshable) => On with
    {
        Refresh = new RefreshPolicy { Enabled = enabled },
        Slots = [.. On.Slots.Select(s => refreshable.Contains(s.Code) ? s with { Refreshable = true } : s)]
    };

    private static string[] Flagged(PageConfig? config) => [.. config!.Slots.Where(sl => sl.Refresh == true).Select(sl => sl.Id)];

    [Fact]
    public void The_starter_keeps_refresh_off_everywhere()
    {
        var starter = AdsSettings.Starter();
        starter.Refresh.ShouldBe(new RefreshPolicy { Enabled = false, Seconds = 60, Max = 3 });
        starter.Slots.ShouldAllBe(s => !s.Refreshable);
        starter.Validate().ShouldBeEmpty();
    }

    [Theory]
    [InlineData(29, false)] [InlineData(30, true)] [InlineData(300, true)] [InlineData(301, false)] [InlineData(0, false)] [InlineData(-5, false)]
    public void Refresh_seconds_are_30_to_300_and_never_clamped(int seconds, bool valid)
    {
        var errors = (AdsSettings.Starter() with { Refresh = new RefreshPolicy { Enabled = true, Seconds = seconds } }).Validate();
        errors.Count.ShouldBe(valid ? 0 : 1);
        if (!valid) errors.Single().ShouldContain("30–300 seconds");
    }

    [Theory]
    [InlineData(0, false)] [InlineData(1, true)] [InlineData(5, true)] [InlineData(6, false)]
    public void Refresh_max_is_1_to_5_and_never_clamped(int max, bool valid)
    {
        var errors = (AdsSettings.Starter() with { Refresh = new RefreshPolicy { Max = max } }).Validate();
        errors.Count.ShouldBe(valid ? 0 : 1);
        if (!valid) errors.Single().ShouldContain("1–5");
    }

    [Fact]
    public void A_document_saved_before_refresh_loads_as_off_and_not_refreshable()
    {
        const string old = """
            {"enabled":true,"gamNetworkCode":"1","slots":[{"code":"top-banner","kind":"top-banner","adUnit":"{section}/top",
            "sizes":[{"minWidth":0,"sizes":[{"width":320,"height":50}]}],"reserve":{"mobile":100,"desktop":250}}],
            "sections":[{"section":"*","slots":["top-banner"]}]}
            """;
        var settings = AdsSettingsJson.Read(old);
        settings.Refresh.ShouldBe(new RefreshPolicy());
        settings.Refresh.Enabled.ShouldBeFalse();
        settings.Slots.Single().Refreshable.ShouldBeFalse();
        PageConfigBuilder.Build(settings with { AdSensePublisherId = "ca-pub-1234567890123456" }, null, null, "ar", false).Config!.Refresh.ShouldBeNull();
    }

    [Fact]
    public void Refresh_survives_a_save_and_read()
    {
        var changed = WithRefresh(true, "top-banner") with { Refresh = new RefreshPolicy { Enabled = true, Seconds = 45, Max = 2 } };
        var back = AdsSettingsJson.Read(AdsSettingsJson.Write(changed));
        back.Refresh.ShouldBe(new RefreshPolicy { Enabled = true, Seconds = 45, Max = 2 });
        back.Slots.Where(s => s.Refreshable).Select(s => s.Code).ShouldBe(["top-banner"]);
    }

    [Fact]
    public void The_page_config_has_no_refresh_when_it_is_off_even_with_refreshable_types()
    {
        var config = PageConfigBuilder.Build(WithRefresh(false, "top-banner"), "p", "sports", "ar", false).Config!;
        config.Refresh.ShouldBeNull();
        Flagged(config).ShouldBeEmpty();
        System.Text.Json.JsonSerializer.Serialize(config, AdsSettingsJson.Options).ShouldNotContain("refresh");
    }

    [Fact]
    public void The_page_config_has_no_refresh_when_on_but_no_refreshable_type_is_used()
    {
        // "rail" is refreshable but no rule shows it, so this page has none.
        PageConfigBuilder.Build(WithRefresh(true, "rail"), "p", "sports", "ar", false).Config!.Refresh.ShouldBeNull();
        PageConfigBuilder.Build(WithRefresh(true), "p", "sports", "ar", false).Config!.Refresh.ShouldBeNull();
    }

    [Fact]
    public void Only_slots_of_refreshable_types_carry_the_flag_and_the_block_has_seconds_and_max()
    {
        var settings = WithRefresh(true, "top-banner", "rail") with { Refresh = new RefreshPolicy { Enabled = true, Seconds = 90, Max = 2 } };
        var config = PageConfigBuilder.Build(settings, "p", "sports", "ar", false).Config!;
        (config.Refresh!.Seconds, config.Refresh.Max).ShouldBe((90, 2));
        Flagged(config).ShouldBe(["top-banner"]);
        var json = System.Text.Json.JsonSerializer.Serialize(config, AdsSettingsJson.Options);
        json.ShouldContain("\"refresh\":{\"seconds\":90,\"max\":2}");
        json.ShouldContain("\"adUnit\":\"/1234567/sports/top\"");
        json.Split("\"refresh\":true").Length.ShouldBe(2); // exactly one slot carries it
    }

    private static AdsSettings WithDirectDeal(AdsSettings s, Deal deal) => s with { Prebid = s.Prebid with { Deals = [deal] } };

    [Fact]
    public void A_slot_type_held_by_an_active_direct_deal_is_left_out_and_refresh_is_omitted_when_none_is_left()
    {
        var both = WithRefresh(true, "top-banner", "mobile-anchor");
        var held = WithDirectDeal(both, new Deal { Id = "d1", Kind = DealKinds.Direct, SlotTypes = ["top-banner"] });
        PageConfigBuilder.Build(held, "p", "sports", "ar", false).Config!.Let(Flagged).ShouldBe(["mobile-anchor"]);

        var all = WithDirectDeal(WithRefresh(true, "top-banner"), new Deal { Id = "d1", Kind = DealKinds.Direct, SlotTypes = ["top-banner"] });
        PageConfigBuilder.Build(all, "p", "sports", "ar", false).Config!.Refresh.ShouldBeNull();
    }

    [Fact]
    public void A_direct_deal_that_is_off_out_of_date_or_for_another_section_or_an_ssp_deal_does_not_block_refresh()
    {
        var today = new DateOnly(2026, 12, 21);
        var s = WithRefresh(true, "top-banner");
        foreach (var deal in new[]
        {
            new Deal { Id = "d1", Kind = DealKinds.Direct, SlotTypes = ["top-banner"], Enabled = false },
            new Deal { Id = "d2", Kind = DealKinds.Direct, SlotTypes = ["top-banner"], To = "2026-12-01" },
            new Deal { Id = "d3", Kind = DealKinds.Direct, SlotTypes = ["top-banner"], Sections = ["obits"] },
            new Deal { Id = "d4", Kind = DealKinds.Ssp, Bidder = "x", SlotTypes = ["top-banner"] },
        })
            PageConfigBuilder.Build(WithDirectDeal(s, deal), "p", "sports", "ar", false, today: today).Config!.Let(Flagged).ShouldBe(["top-banner"]);
        // section-aware: the deal blocks its own section
        PageConfigBuilder.Build(WithDirectDeal(s, new Deal { Id = "d3", Kind = DealKinds.Direct, SlotTypes = ["top-banner"], Sections = ["obits"] }),
            "p", "obits", "ar", false, today: today).Config!.Refresh.ShouldBeNull();
    }

    [Fact]
    public void A_placed_refreshable_slot_counts_as_used()
    {
        var settings = WithRefresh(true, "rail");
        var placed = new[] { new PlacedSlot("rail", "side") };
        PageConfigBuilder.Build(settings, "p", "sports", "ar", false, placed).Config!.Let(Flagged).ShouldBe(["side"]);
    }
}
