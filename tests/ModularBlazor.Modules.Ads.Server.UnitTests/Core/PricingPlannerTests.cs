using ModularBlazor.Modules.Ads.Server.Core.Gam;
using ModularBlazor.Modules.Ads.Server.Core.Settings;
using Shouldly;
using Xunit;

namespace ModularBlazor.Modules.Ads.Server.UnitTests.Core;

public class PricingPlannerTests
{
    [Fact]
    public void One_rule_per_tier_and_the_default_tier_excludes_every_listed_country()
    {
        var plan = PricingPlanner.Plan(AdsSettings.Starter());
        plan.Problems.ShouldBeEmpty();
        plan.Rules.Count.ShouldBe(8);
        var egypt = plan.Rules.Single(r => r.Tier == "eg");
        egypt.DisplayName.ShouldBe("ads-server: eg any");
        egypt.Countries.ShouldBe(["EG"]);
        egypt.Floors.ShouldBe([new PlannedFloor("display", null, 0.05m)]);
        var rest = plan.Rules.Single(r => r.Tier == "row");
        rest.Countries.ShouldBeEmpty();
        rest.ExcludedCountries.ShouldContain("SA");
        rest.ExcludedCountries.ShouldContain("GB");
    }

    [Fact]
    public void More_than_five_floors_in_a_rule_are_cut_with_a_problem()
    {
        var settings = AdsSettings.Starter() with
        {
            Floors = [.. new[] { "300x250", "336x280", "728x90", "970x90", "970x250", "320x50" }.Select(s => new FloorRule { Tier = "sa", Size = s, CpmUsd = 1 })]
        };
        var plan = PricingPlanner.Plan(settings);
        plan.Rules.Single().Floors.Count.ShouldBe(5);
        plan.Problems.ShouldHaveSingleItem().ShouldContain("6 floors");
    }

    [Fact]
    public void Devices_get_their_own_rules()
    {
        var settings = AdsSettings.Starter() with
        {
            Floors = [new FloorRule { Tier = "kw", Device = "mobile", CpmUsd = 0.5m }, new FloorRule { Tier = "kw", Device = "desktop", Size = "728x90", CpmUsd = 1 }]
        };
        PricingPlanner.Plan(settings).Rules.Select(r => r.DisplayName).ShouldBe(["ads-server: kw desktop", "ads-server: kw mobile"]);
    }
}
