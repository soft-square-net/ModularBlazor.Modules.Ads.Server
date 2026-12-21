using System.Text.Json.Nodes;
using ModularBlazor.Modules.Ads.Server.Core.Prebid;
using ModularBlazor.Modules.Ads.Server.Core.Settings;
using Shouldly;
using Xunit;

namespace ModularBlazor.Modules.Ads.Server.UnitTests.Core;

public class PrebidDataTests
{
    private static AdsSettings Settings() => AdsSettings.Starter() with
    {
        Floors =
        [
            new FloorRule { Tier = "sa", Format = FloorFormats.Display, CpmUsd = 0.4m },
            new FloorRule { Tier = "sa", Format = FloorFormats.Display, Size = "300x250", Device = FloorDevices.Mobile, CpmUsd = 0.6m },
            new FloorRule { Tier = "sa", Format = FloorFormats.Video, CpmUsd = 1.5m },
            new FloorRule { Tier = "row", Format = FloorFormats.Display, CpmUsd = 0.05m }
        ],
        Prebid = new PrebidSettings
        {
            Enabled = true, PbsUrl = "https://pbs.example.com",
            Bidders =
            [
                new Bidder { Code = "rubicon", Params = new Dictionary<string, string> { ["top-banner"] = """{"zoneId":7}""", ["*"] = """{"zoneId":1}""" } },
                new Bidder { Code = "criteo", Mode = BidderModes.Browser, Params = new Dictionary<string, string> { ["*"] = """{"p":1}""" } }
            ]
        }
    };

    [Fact]
    public void Floors_are_the_gam_floor_table_of_the_viewers_tier()
    {
        var data = FloorsData.Build(Settings(), "sa", 4);
        data["currency"]!.GetValue<string>().ShouldBe("USD");
        var group = data["modelGroups"]![0]!;
        group["modelVersion"]!.GetValue<string>().ShouldBe("v4-sa");
        group["schema"]!["fields"]!.AsArray().Select(n => n!.GetValue<string>()).ShouldBe(["mediaType", "size", "deviceType"]);
        var values = group["values"]!.AsObject();
        values["banner|*|*"]!.GetValue<decimal>().ShouldBe(0.4m);
        values["banner|300x250|mobile"]!.GetValue<decimal>().ShouldBe(0.6m);
        values["video|*|*"]!.GetValue<decimal>().ShouldBe(1.5m);
        group["default"]!.GetValue<decimal>().ShouldBe(0.4m);
    }

    [Fact]
    public void A_tier_without_floors_gets_the_default_tiers()
    {
        var group = FloorsData.Build(Settings(), "kw", 1)["modelGroups"]![0]!;
        group["values"]!["banner|*|*"]!.GetValue<decimal>().ShouldBe(0.05m);
    }

    [Fact]
    public void The_currency_file_converts_to_and_from_usd()
    {
        var file = CurrencyFile.Build(Settings().Prebid, new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero));
        file["dataAsOf"]!.GetValue<string>().ShouldBe("2026-12-09");
        var conversion = file["conversions"]! /* Prebid reads "conversions", plural */;
        conversion["USD"]!["SAR"]!.GetValue<decimal>().ShouldBe(3.75m);
        conversion["SAR"]!["USD"]!.GetValue<decimal>().ShouldBe(0.26666667m);
    }

    [Fact]
    public void The_default_buckets_need_424_line_items_in_one_order()
    {
        var plan = LineItemPlanner.Plan(Settings());
        plan.TotalLineItems.ShouldBe(424);
        plan.Orders.Count.ShouldBe(1);
        plan.Orders[0].FirstCpm.ShouldBe(0.01m);
        plan.Orders[0].LastCpm.ShouldBe(20m);
        plan.Sizes.ShouldContain("728x90");
    }

    [Fact]
    public void More_than_450_line_items_split_into_orders_with_a_note()
    {
        var settings = Settings() with { Prebid = Settings().Prebid with { Buckets = [new(10m, 0.01m)] } };
        var plan = LineItemPlanner.Plan(settings);
        plan.TotalLineItems.ShouldBe(1000);
        plan.Orders.Select(o => o.LineItems).ShouldBe([450, 450, 100]);
        plan.Problems.ShouldContain(p => p.Contains("3 orders"));
    }

    [Fact]
    public void The_line_items_match_the_winning_price_whichever_bidder_so_house_needs_none_of_its_own()
    {
        var settings = Settings();
        var plan = LineItemPlanner.Plan(settings);
        plan.Notes.ShouldNotBeNull();
        plan.Notes!.ShouldContain(LineItemPlanner.HouseNeedsNoLineItems);
        plan.Notes!.Single().ShouldContain("hb_pb");

        // Adding bidders, ours included, changes nothing in the plan: it has no bidder in it.
        var withHouse = settings with
        {
            Prebid = settings.Prebid with { Bidders = [.. settings.Prebid.Bidders, new Bidder { Code = LineItemPlanner.HouseBidder, Mode = BidderModes.Browser }] }
        };
        var again = LineItemPlanner.Plan(withHouse);
        again.TotalLineItems.ShouldBe(plan.TotalLineItems);
        again.Orders.ShouldBe(plan.Orders);
        again.Orders.ShouldAllBe(o => o.LineItems <= LineItemPlanner.MaxPerOrder);
        again.Deals.ShouldBeEmpty();
    }

    [Fact]
    public void The_planned_orders_stay_within_450_whatever_the_bidders_and_the_note_stays()
    {
        var settings = Settings() with { Prebid = Settings().Prebid with { Buckets = [new(10m, 0.01m)] } };
        var plan = LineItemPlanner.Plan(settings);
        plan.Orders.ShouldAllBe(o => o.LineItems <= LineItemPlanner.MaxPerOrder);
        plan.Notes!.ShouldContain(LineItemPlanner.HouseNeedsNoLineItems);
    }

    [Fact]
    public void Stored_requests_carry_the_price_granularity_and_only_server_bidders_per_slot()
    {
        var settings = Settings();
        var answer = PbsStoredRequests.Answer(settings, ["ads"], ["ads-top-banner", "ads-in-article", "ads-unknown"]);
        var request = answer["requests"]!["ads"]!;
        request["tmax"]!.GetValue<int>().ShouldBe(550);
        request["ext"]!["prebid"]!["targeting"]!["pricegranularity"]!["ranges"]!.AsArray().Count.ShouldBe(3);

        var imps = answer["imps"]!.AsObject();
        imps.Select(i => i.Key).ShouldBe(["ads-top-banner", "ads-in-article"], ignoreOrder: true);
        var bidders = imps["ads-top-banner"]!["ext"]!["prebid"]!["bidder"]!.AsObject();
        bidders.Select(b => b.Key).ShouldBe(["rubicon"]); // criteo runs in the browser
        bidders["rubicon"]!["zoneId"]!.GetValue<int>().ShouldBe(7);
        imps["ads-in-article"]!["ext"]!["prebid"]!["bidder"]!["rubicon"]!["zoneId"]!.GetValue<int>().ShouldBe(1);
    }

    [Fact]
    public void Stored_requests_answer_only_what_was_asked_for()
    {
        var answer = PbsStoredRequests.Answer(Settings(), [], ["ads-top-banner"]);
        answer["requests"]!.AsObject().Count.ShouldBe(0);
        answer["imps"]!.AsObject().Count.ShouldBe(1);
    }
}
