using ModularBlazor.Modules.Ads.Server.Core.Settings;
using ModularBlazor.Modules.Ads.Server.Core.Stats;
using Shouldly;
using Xunit;

namespace ModularBlazor.Modules.Ads.Server.UnitTests.Core;

public class BidStatsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 23, 59, 0, TimeSpan.Zero);

    private static AdsSettings Settings() => AdsSettings.Starter() with
    {
        Prebid = new PrebidSettings { Enabled = true, PbsUrl = "https://p.example.com", Bidders = [new Bidder { Code = "rubicon" }] }
    };

    private static BidEvent Event(string outcome, decimal? cpm = null, string bidder = "rubicon") =>
        new(bidder, "top-banner", "728x90", outcome, cpm);

    [Fact]
    public void Events_are_counted_per_key_and_scaled_by_the_sample()
    {
        var (counters, skipped, problem) = BidStatBuilder.Build(Settings(),
            new BidReport(10, [Event("bid", 0.373m), Event("bid", 0.379m), Event("timeout")]), "sa", Now);
        problem.ShouldBeNull();
        skipped.ShouldBe(0);
        counters.Count.ShouldBe(2);
        var bid = counters[new BidStatKey(20261209, "sa", "rubicon", "top-banner", "728x90", "bid", 0.37m)];
        bid.Events.ShouldBe(2);
        bid.Estimated.ShouldBe(20m);
        counters[new BidStatKey(20261209, "sa", "rubicon", "top-banner", "728x90", "timeout", 0m)].Events.ShouldBe(1);
    }

    [Fact]
    public void Unknown_bidders_slots_sizes_outcomes_and_missing_cpms_are_skipped()
    {
        var report = new BidReport(100,
        [
            Event("bid", 1m, bidder: "ghost"),
            new("rubicon", "no-such-slot", "728x90", "bid", 1m),
            new("rubicon", "top-banner", "big", "bid", 1m),
            Event("weird", 1m),
            Event("bid", null),
            Event("bid", 5000m),
            Event("won", 1.234m)
        ]);
        var (counters, skipped, _) = BidStatBuilder.Build(Settings(), report, "row", Now);
        skipped.ShouldBe(6);
        counters.Single().Key.CpmBucket.ShouldBe(1.23m);
    }

    [Fact]
    public void A_report_is_limited_in_size_and_sample()
    {
        var many = new BidReport(10, [.. Enumerable.Range(0, BidStatBuilder.MaxEvents + 1).Select(_ => Event("timeout"))]);
        BidStatBuilder.Build(Settings(), many, "sa", Now).Problem.ShouldNotBeNull();
        BidStatBuilder.Build(Settings(), new BidReport(0, [Event("timeout")]), "sa", Now).Problem.ShouldNotBeNull();
    }

    [Fact]
    public void The_day_is_the_utc_day() =>
        BidStatKey.DayOf(new DateTimeOffset(2026, 12, 10, 1, 0, 0, TimeSpan.FromHours(3))).ShouldBe(20261209);

    private static BidStat Stat(string tier, string outcome, decimal cpm, decimal estimated, string bidder = "rubicon")
    {
        var stat = new BidStat(new BidStatKey(20261209, tier, bidder, "top-banner", "728x90", outcome, cpm));
        stat.Add(1, estimated);
        return stat;
    }

    [Fact]
    public void The_measurement_suggests_a_floor_that_keeps_nine_in_ten_wins_and_never_exceeds_the_median()
    {
        var wins = new[]
        {
            Stat("sa", "won", 0.10m, 50), Stat("sa", "won", 0.30m, 150), Stat("sa", "won", 0.50m, 300), Stat("sa", "won", 1.00m, 500)
        };
        var report = Measurement.Build(Settings() with { Floors = [new FloorRule { Tier = "sa", CpmUsd = 0.05m }] }, wins, 20261203, 20261209);
        var sa = report.Tiers.Single(t => t.Tier == "sa");
        sa.Won.ShouldBe(1000m);
        sa.MedianWinningBid.ShouldBe(0.5m);
        sa.CurrentFloor.ShouldBe(0.05m);
        sa.SuggestedFloor.ShouldBe(0.3m); // drops the 5 % of wins below it; 0.5 (the median) would drop 20 %, too many
        sa.FillLost.ShouldBe(0.05m);
    }

    [Fact]
    public void Too_few_wins_give_no_suggestion_yet()
    {
        var report = Measurement.Build(Settings(), [Stat("sa", "won", 0.3m, 10)], 20261209, 20261209);
        report.Tiers.Single(t => t.Tier == "sa").SuggestedFloor.ShouldBeNull();
    }

    [Fact]
    public void Bidder_rows_show_wins_timeouts_and_the_median_bid()
    {
        var stats = new[]
        {
            Stat("sa", "bid", 0.20m, 80), Stat("sa", "bid", 0.60m, 20), Stat("sa", "won", 0.60m, 20),
            Stat("sa", "timeout", 0m, 30), Stat("sa", "belowfloor", 0.01m, 5)
        };
        var row = Measurement.Build(Settings(), stats, 1, 2).Bidders.Single();
        row.Bids.ShouldBe(100m);
        row.Won.ShouldBe(20m);
        row.WinRate.ShouldBe(0.2m);
        row.Timeouts.ShouldBe(30m);
        row.BelowFloor.ShouldBe(5m);
        row.MedianBid.ShouldBe(0.20m);
    }

    [Fact]
    public void A_weighted_median_follows_the_weights() =>
        Measurement.WeightedMedian([(1m, 1m), (2m, 1m), (10m, 100m)]).ShouldBe(10m);
}
