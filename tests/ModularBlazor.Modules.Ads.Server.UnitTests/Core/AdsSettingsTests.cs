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
