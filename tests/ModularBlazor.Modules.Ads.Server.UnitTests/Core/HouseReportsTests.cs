using System.Reflection;
using ModularBlazor.Modules.Ads.Server.Core.Campaigns;
using ModularBlazor.Modules.Ads.Server.Core.House;
using ModularBlazor.Modules.Ads.Server.Core.Settings;
using Shouldly;
using Xunit;

namespace ModularBlazor.Modules.Ads.Server.UnitTests.Core;

/// <summary>The campaign report's days, sums, value and goal, and its CSV.</summary>
public class HouseReportsTests
{
    private const int Today = 20270303;
    private static readonly AdsSettings Settings = AdsSettings.Starter() with { Enabled = true, GamNetworkCode = "1234567" };

    private static Campaign CampaignOf(CampaignData data, int id = 7)
    {
        var campaign = Campaign.Create(data, Settings, "u1", TestClock.Start);
        for (var type = campaign.GetType(); type is not null; type = type.BaseType)
            if (type.GetProperty("Id", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly) is { } property)
            {
                property.SetMethod!.Invoke(campaign, [id]);
                break;
            }
        return campaign;
    }

    private static CampaignData Cpm(long? goal = 1000, bool even = false, string name = "Dates") => new()
    {
        AdvertiserId = 1, Name = name, Pricing = "cpm", From = "2027-03-01", To = "2027-03-10", ImpressionGoal = goal, EvenPacing = even,
        Prices = [new TierPrice { Tier = "sa", Amount = 30, Currency = "SAR" }, new TierPrice { Tier = "us", Amount = 4, Currency = "USD" }]
    };

    private static HouseStat Stat(int day, int creative, string tier, string slot, long shown = 0, long clicks = 0, long won = 0, long lost = 0)
    {
        var stat = new HouseStat(new HouseStatKey(day, 7, creative, tier, slot));
        stat.Add(shown, clicks, won, lost);
        return stat;
    }

    [Theory]
    [InlineData(null, null, 20270202, 20270303)] // the last 30 days up to today
    [InlineData("2027-01-01", "2027-01-31", 20270101, 20270131)]
    [InlineData("2027-02-10", null, 20270210, 20270303)]
    [InlineData(null, "2027-01-31", 20270102, 20270131)]
    [InlineData("2027-03-03", "2027-03-03", 20270303, 20270303)]
    public void The_days_default_to_the_last_thirty(string? from, string? to, int expectedFrom, int expectedTo) =>
        HouseReports.Range(from, to, Today, out var error).ShouldBe((expectedFrom, expectedTo), error);

    [Theory]
    [InlineData("2027-13-01", null)]
    [InlineData("yesterday", null)]
    [InlineData(null, "2027-3-1")]
    [InlineData("2027-03-05", "2027-03-01")] // backwards
    [InlineData("2026-01-01", "2027-03-03")] // more than 366 days
    public void A_bad_range_is_refused_with_a_reason(string? from, string? to)
    {
        HouseReports.Range(from, to, Today, out var error).ShouldBeNull();
        error.ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public void The_longest_range_is_366_days()
    {
        HouseReports.Range("2026-03-03", "2027-03-03", Today, out _).ShouldNotBeNull(); // 366 days: a leap-free year plus the first day
        HouseReports.Range("2026-03-02", "2027-03-03", Today, out _).ShouldBeNull();
    }

    [Fact]
    public void Counters_are_summed_per_day_and_creative_over_tiers_and_slots_and_valued_at_each_tiers_price()
    {
        var stats = new[]
        {
            Stat(20270302, 11, "sa", "in-article", shown: 2000, clicks: 20, won: 30, lost: 10), // 30 SAR / 3.75 = 8 USD per thousand
            Stat(20270302, 11, "us", "top-banner", shown: 1000, clicks: 5, won: 5, lost: 5),     // 4 USD per thousand
            Stat(20270302, 12, "sa", "in-article", shown: 500, clicks: 0, lost: 7),
            Stat(20270303, 11, "sa", "in-article", shown: 100, clicks: 1, won: 1),
            Stat(20270101, 11, "sa", "in-article", shown: 9999),                                 // outside the range
            Stat(20270302, 13, "row", "in-article", shown: 1000)                                  // no price in this tier: no value
        };
        var report = HouseReports.Build(CampaignOf(Cpm()), Settings, stats, shownTotal: 14599, Today, 20270201, 20270303);

        report.Rows.Select(r => (r.Day, r.CreativeId)).ShouldBe([("2027-03-02", 11), ("2027-03-02", 12), ("2027-03-02", 13), ("2027-03-03", 11)]);
        var first = report.Rows[0];
        (first.Shown, first.Clicks, first.Ctr, first.Won, first.Lost).ShouldBe((3000L, 25L, 0.0083m, 35L, 15L));
        first.DeliveredValueUsd.ShouldBe(20.26m); // (2000 + 30) x 8 / 1000 + (1000 + 5) x 4 / 1000: a win stands for a view
        report.Rows[1].DeliveredValueUsd.ShouldBe(4m);
        report.Rows[2].DeliveredValueUsd.ShouldBe(0m);
        report.Rows[3].DeliveredValueUsd.ShouldBe(0.808m);
        var totals = report.Totals;
        (totals.Shown, totals.Clicks, totals.Won, totals.Lost).ShouldBe((4600L, 26L, 36L, 22L));
        totals.DeliveredValueUsd.ShouldBe(25.068m);
        totals.Ctr.ShouldBe(0.0057m);
        report.Rows.Sum(r => r.Shown).ShouldBe(totals.Shown);
        (report.From, report.To, report.Currency, report.CampaignId, report.Name).ShouldBe(("2027-02-01", "2027-03-03", "USD", 7, "Dates"));
    }

    [Fact]
    public void A_win_counts_as_a_view_for_the_value_because_a_google_delivered_ad_has_no_view_count()
    {
        var report = HouseReports.Build(CampaignOf(Cpm()), Settings, [Stat(20270302, 11, "us", "top-banner", shown: 0, won: 500)], shownTotal: 0, Today, 20270201, 20270303);

        report.Rows.Single().DeliveredValueUsd.ShouldBe(2m); // 500 x 4 / 1000
        report.Totals.DeliveredValueUsd.ShouldBe(2m);
    }

    [Fact]
    public void A_campaign_with_no_views_has_an_empty_table_and_zero_totals_without_dividing_by_zero()
    {
        var report = HouseReports.Build(CampaignOf(Cpm()), Settings, [], 0, Today, 20270201, 20270303);
        report.Rows.ShouldBeEmpty();
        report.Totals.ShouldBe(new ReportTotals(0, 0, 0m, 0, 0, 0m));
    }

    [Fact]
    public void The_goal_says_how_far_the_campaign_is_against_even_spreading()
    {
        // 10 days, 1000 views: by the end of day 3 it should have 300.
        var behind = HouseReports.Build(CampaignOf(Cpm(even: true)), Settings, [], 250, Today, 20270201, 20270303).Goal;
        (behind.ImpressionGoal, behind.ShownTotal, behind.TargetToDate, behind.Remaining, behind.Pacing, behind.EvenPacing).ShouldBe((1000L, 250L, 300m, 750L, "behind", true));
        HouseReports.Build(CampaignOf(Cpm()), Settings, [], 300, Today, 20270201, 20270303).Goal.Pacing.ShouldBe("on-track");
        var met = HouseReports.Build(CampaignOf(Cpm()), Settings, [], 1200, Today, 20270201, 20270303).Goal;
        (met.Pacing, met.Remaining).ShouldBe(("met", 0L));
        HouseReports.Build(CampaignOf(Cpm(goal: null)), Settings, [], 5, Today, 20270201, 20270303).Goal.Pacing.ShouldBe("none");
    }

    [Fact]
    public void A_sponsorship_delivers_no_value_per_view_and_shows_its_booked_price_in_dollars()
    {
        var sponsor = new CampaignData
        {
            AdvertiserId = 1, Name = "Sponsor", Pricing = "sponsorship", From = "2027-03-01", To = "2027-03-10", FlatPrice = 3750, FlatCurrency = "SAR"
        };
        var report = HouseReports.Build(CampaignOf(sponsor), Settings, [Stat(20270303, 11, "sa", "in-article", shown: 5000, clicks: 50)], 5000, Today, 20270301, 20270303);
        report.Rows.Single().DeliveredValueUsd.ShouldBe(0m);
        report.Totals.DeliveredValueUsd.ShouldBe(0m);
        report.Goal.FlatPriceUsd.ShouldBe(1000m);
        report.Goal.Pacing.ShouldBe("none");
    }

    [Fact]
    public void The_csv_has_a_header_a_row_per_day_and_creative_and_a_total()
    {
        var report = HouseReports.Build(CampaignOf(Cpm()), Settings, [Stat(20270303, 11, "sa", "in-article", shown: 2000, clicks: 10, won: 3, lost: 1)], 2000, Today, 20270301, 20270303);
        HouseReports.Csv(report).ShouldBe(
            "day,creative,shown,clicks,ctr,won,lost,delivered_value_usd\r\n" +
            "2027-03-03,11,2000,10,0.005,3,1,16.024\r\n" +
            "total,,2000,10,0.005,3,1,16.024\r\n");
    }

    [Theory]
    [InlineData("plain", "plain")]
    [InlineData("a,b", "\"a,b\"")]
    [InlineData("say \"hi\"", "\"say \"\"hi\"\"\"")]
    [InlineData("two\nlines", "\"two\nlines\"")]
    [InlineData("=SUM(A1)", "'=SUM(A1)")]
    [InlineData("+1", "'+1")]
    [InlineData("-1", "'-1")]
    [InlineData("@cmd", "'@cmd")]
    [InlineData("\t=1", "'\t=1")]
    [InlineData("=a,b", "\"'=a,b\"")]
    [InlineData("", "")]
    [InlineData(null, "")]
    [InlineData("a=b", "a=b")]
    public void A_csv_cell_is_quoted_when_it_needs_it_and_cannot_start_a_formula(string? value, string expected) =>
        HouseReports.Cell(value).ShouldBe(expected);
}
