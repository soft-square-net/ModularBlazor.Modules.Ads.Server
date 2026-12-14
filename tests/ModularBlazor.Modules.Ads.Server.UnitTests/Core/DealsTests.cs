using ModularBlazor.Modules.Ads.Server.Core.Prebid;
using ModularBlazor.Modules.Ads.Server.Core.Pages;
using ModularBlazor.Modules.Ads.Server.Core.Settings;
using ModularBlazor.Modules.Ads.Server.Core.Stats;
using Shouldly;
using Xunit;

namespace ModularBlazor.Modules.Ads.Server.UnitTests.Core;

public class DealsTests
{
    private static readonly DateOnly Today = new(2026, 12, 9);

    private static Deal Ssp(string id = "d1", string dealId = "DEAL-1", decimal cpm = 2m) =>
        new() { Id = id, Kind = DealKinds.Ssp, Bidder = "rubicon", DealId = dealId, CpmUsd = cpm };

    private static AdsSettings Settings(params Deal[] deals) => AdsSettings.Starter() with
    {
        Enabled = true,
        GamNetworkCode = "1234567", AdSensePublisherId = "ca-pub-1234567890123456",
        Prebid = new PrebidSettings
        {
            Enabled = true, PbsUrl = "https://p.example.com", Deals = deals,
            Bidders = [new Bidder { Code = "rubicon", SendDeals = true }]
        }
    };

    [Fact]
    public void A_valid_ssp_deal_and_a_direct_deal_pass()
    {
        var direct = new Deal { Id = "gam-1", Kind = DealKinds.Direct, DealId = "PG-77", CpmUsd = 5m };
        Settings(Ssp(), direct).Validate().ShouldBeEmpty();
    }

    [Fact]
    public void Bad_deals_are_refused()
    {
        var bad = new[]
        {
            Ssp(id: "Bad Id"), Ssp(dealId: "no spaces"), Ssp(cpm: -1m), Ssp() with { Bidder = "ghost" }, Ssp() with { Kind = "x" },
            Ssp() with { SlotTypes = ["nope"] }, Ssp() with { From = "12/12/2026" }, Ssp() with { From = "2026-12-10", To = "2026-12-01" }
        };
        foreach (var deal in bad) Settings(deal).Validate().ShouldNotBeEmpty($"{deal}");
        Settings(Ssp(), Ssp()).Validate().ShouldContain(e => e.Contains("more than once"));
    }

    [Fact]
    public void Deals_run_within_their_dates_and_only_when_enabled()
    {
        var deal = Ssp() with { From = "2026-12-09", To = "2026-12-10" };
        deal.ActiveOn(Today).ShouldBeTrue();
        deal.ActiveOn(Today.AddDays(-1)).ShouldBeFalse();
        deal.ActiveOn(Today.AddDays(2)).ShouldBeFalse();
        (deal with { Enabled = false }).ActiveOn(Today).ShouldBeFalse();
    }

    [Fact]
    public void The_page_lists_only_running_ssp_deals_that_cover_its_slots_and_section()
    {
        var settings = Settings(
            Ssp("a", "A"),
            Ssp("b", "B") with { Sections = ["sports"] },
            Ssp("c", "C") with { To = "2026-12-01" },
            Ssp("d", "D") with { SlotTypes = ["top-banner"] },
            new Deal { Id = "e", Kind = DealKinds.Direct, DealId = "E", CpmUsd = 3m });
        var config = PageConfigBuilder.Build(settings, "p1", "news", "ar", false, today: Today).Config!;
        config.Prebid!.Deals!.Items.Select(i => i.DealId).ShouldBe(["A", "D"]);
        config.Prebid.Deals.Items[1].SlotTypes.ShouldBe(["top-banner"]);
        config.Prebid.Deals.EnforceFloor.ShouldBeFalse();
    }

    [Fact]
    public void No_deals_means_no_deals_block()
    {
        PageConfigBuilder.Build(Settings(), "p1", "news", "ar", false, today: Today).Config!.Prebid!.Deals.ShouldBeNull();
    }

    [Fact]
    public void The_page_marks_the_deals_of_server_bidders_that_want_them()
    {
        var settings = Settings(Ssp("a", "A"), Ssp("b", "B") with { Sections = ["news"] }, Ssp("c", "C") with { Bidder = "other" },
            Ssp("d", "D") with { Bidder = "inpage" });
        settings = settings with
        {
            Prebid = settings.Prebid with
            {
                Bidders =
                [
                    new Bidder { Code = "rubicon", SendDeals = true },
                    new Bidder { Code = "other" },
                    new Bidder { Code = "inpage", Mode = BidderModes.Browser, SendDeals = true }
                ]
            }
        };
        var items = PageConfigBuilder.Build(settings, "p1", "news", "ar", false, today: Today).Config!.Prebid!.Deals!.Items;
        items.Select(i => (i.DealId, i.Send)).ShouldBe([("A", true), ("B", true), ("C", null), ("D", null)]);
    }

    [Fact]
    public void The_plan_puts_deal_line_items_above_the_prebid_ones()
    {
        var settings = Settings(Ssp("a", "A", 2m), new Deal { Id = "g", Kind = DealKinds.Direct, DealId = "PG-1", CpmUsd = 4m }, Ssp("off", "X") with { Enabled = false });
        var plan = LineItemPlanner.Plan(settings);
        plan.Deals!.Count.ShouldBe(2);
        plan.Deals[0].Kind.ShouldBe(DealKinds.Direct);
        plan.Deals[0].Priority.ShouldBeLessThan(plan.Deals[1].Priority);
        plan.Deals[1].Priority.ShouldBeLessThan(LineItemPlanner.PrebidPriority);
        plan.Deals[1].KeyValue.ShouldBe("hb_deal_rubicon");
        plan.TotalLineItems.ShouldBe(LineItemPlanner.PricePoints(settings.Prebid).Count() + 1);
    }

    [Fact]
    public void The_measurement_has_a_row_per_deal()
    {
        BidStat Make(string outcome, decimal cpm, decimal est)
        {
            var stat = new BidStat(new BidStatKey(20261209, "sa", "rubicon", "top-banner", "728x90", outcome, cpm, "", "A"));
            stat.Add(1, est);
            return stat;
        }
        var report = Measurement.Build(Settings(Ssp()), [Make("bid", 2m, 10m), Make("won", 2m, 4m), Make("lost", 2m, 3m)], 20261203, 20261209);
        var row = report.Deals!.Single();
        (row.Bids, row.Won, row.Lost, row.MedianBid).ShouldBe((10m, 4m, 3m, 2m));
    }
}
