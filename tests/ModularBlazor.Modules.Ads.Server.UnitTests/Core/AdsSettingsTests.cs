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
    public void The_starter_has_the_five_kinds_and_is_valid_with_ads_on()
    {
        var starter = AdsSettings.Starter();
        starter.Slots.Select(s => s.Kind).ShouldBe(["top-banner", "in-article", "mobile-anchor", "rail", "between"]);
        starter.Slots.ShouldAllBe(s => s.Placeable);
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
