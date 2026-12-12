using ModularBlazor.Modules.Ads.Server.Core.Pages;
using ModularBlazor.Modules.Ads.Server.Core.Settings;
using ModularBlazor.Modules.Ads.Server.Core.Stats;
using Shouldly;
using Xunit;

namespace ModularBlazor.Modules.Ads.Server.UnitTests.Core;

public class ContextualSignalsTests
{
    private static ContextualSettings Contextual(bool enabled = true) => new()
    {
        Enabled = enabled,
        SectionCategories = new Dictionary<string, IReadOnlyList<string>>
        {
            ["news"] = ["640", "598"],
            [SectionRule.AnySection] = ["53"]
        }
    };

    private static AdsSettings Settings(bool contextual = true) => AdsSettings.Starter() with
    {
        Enabled = true,
        GamNetworkCode = "1234567",
        Prebid = new PrebidSettings
        {
            Enabled = true, PbsUrl = "https://p.example.com", Bidders = [new Bidder { Code = "rubicon" }], Contextual = Contextual(contextual)
        }
    };

    [Fact]
    public void Tags_are_cleaned_capped_and_made_distinct()
    {
        var raw = new[] { " Gulf ", "gulf", "a,b", "", "x\u0007y", new string('z', 60) }
            .Concat(Enumerable.Range(1, 20).Select(i => $"tag{i}"));
        var clean = PageConfigBuilder.CleanTags(raw);
        clean.Count.ShouldBe(PageConfigBuilder.MaxTags);
        clean[0].ShouldBe("Gulf");
        clean[1].ShouldBe("ab");
        clean[2].ShouldBe("xy");
        clean[3].Length.ShouldBe(PageConfigBuilder.MaxTagLength);
    }

    [Fact]
    public void The_page_carries_language_keywords_and_the_sections_iab_categories()
    {
        var (config, _) = PageConfigBuilder.Build(Settings(), "p1", "news", "ar-SA", false, tags: ["اقتصاد", "نفط"]);
        var site = config!.Prebid!.Ortb2!["site"]!;
        site["content"]!["language"]!.GetValue<string>().ShouldBe("ar");
        site["content"]!["keywords"]!.GetValue<string>().ShouldBe("اقتصاد,نفط");
        site["content"]!["cat"]!.AsArray().Select(c => c!.GetValue<string>()).ShouldBe(["640", "598"]);
        site["content"]!["cattax"]!.GetValue<int>().ShouldBe(7);
        site["sectioncat"]!.AsArray().Count.ShouldBe(2);
    }

    [Fact]
    public void An_unmapped_section_uses_the_star_categories_and_no_tags_means_no_keywords()
    {
        var (config, _) = PageConfigBuilder.Build(Settings(), "p1", "sports", "ar", false);
        var content = config!.Prebid!.Ortb2!["site"]!["content"]!;
        content["cat"]!.AsArray().Single()!.GetValue<string>().ShouldBe("53");
        content["keywords"].ShouldBeNull();
    }

    [Fact]
    public void Off_means_no_signals()
    {
        PageConfigBuilder.Build(Settings(contextual: false), "p1", "news", "ar", false, tags: ["x"]).Config!.Prebid!.Ortb2.ShouldBeNull();
    }

    [Theory]
    [InlineData("news", "64a")]
    [InlineData("news", "12345")]
    [InlineData("bad section!", "640")]
    public void Bad_category_ids_and_section_keys_are_refused(string section, string id)
    {
        var settings = new ContextualSettings { Enabled = true, SectionCategories = new Dictionary<string, IReadOnlyList<string>> { [section] = [id] } };
        settings.Validate().ShouldNotBeEmpty();
    }

    [Fact]
    public void At_most_eight_categories_per_section()
    {
        var ids = Enumerable.Range(1, 9).Select(i => i.ToString()).ToList();
        new ContextualSettings { SectionCategories = new Dictionary<string, IReadOnlyList<string>> { ["news"] = ids } }.Validate().ShouldNotBeEmpty();
    }

    // ----- loss reasons -----

    private static AdsSettings Stats() => AdsSettings.Starter() with
    {
        Prebid = new PrebidSettings { Enabled = true, PbsUrl = "https://p.example.com", Bidders = [new Bidder { Code = "rubicon" }] }
    };

    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Lost_bids_are_counted_with_their_reason_and_deal()
    {
        var report = new BidReport(100,
        [
            new("rubicon", "top-banner", "728x90", "lost", 0.42m, "lost-google"),
            new("rubicon", "top-banner", "728x90", "lost", 0.42m, "lost-google"),
            new("rubicon", "top-banner", "728x90", "lost", 0.40m, "lost-other", "deal-1"),
            new("rubicon", "top-banner", "728x90", "belowfloor", 0.01m, "floor"),
            new("rubicon", "top-banner", "728x90", "timeout", null, "timeout")
        ]);
        var (counters, skipped, problem) = BidStatBuilder.Build(Stats(), report, "sa", Now);
        problem.ShouldBeNull();
        skipped.ShouldBe(0);
        counters.Count.ShouldBe(4);
        counters[new BidStatKey(20261209, "sa", "rubicon", "top-banner", "728x90", "lost", 0.42m, "lost-google")].Events.ShouldBe(2);
        counters[new BidStatKey(20261209, "sa", "rubicon", "top-banner", "728x90", "lost", 0.40m, "lost-other", "deal-1")].Events.ShouldBe(1);
    }

    [Fact]
    public void Unknown_reasons_and_bad_deal_ids_are_skipped_and_old_reports_still_work()
    {
        var report = new BidReport(100,
        [
            new("rubicon", "top-banner", "728x90", "lost", 0.4m, "because"),
            new("rubicon", "top-banner", "728x90", "bid", 0.4m, null, "bad deal!"),
            new("rubicon", "top-banner", "728x90", "bid", 0.4m)
        ]);
        var (counters, skipped, _) = BidStatBuilder.Build(Stats(), report, "sa", Now);
        skipped.ShouldBe(2);
        counters.Single().Key.Reason.ShouldBe("");
    }

    [Fact]
    public void The_measurement_counts_bids_lost_to_google_and_to_other_line_items()
    {
        var stats = new List<BidStat>();
        BidStat Make(string outcome, string reason, decimal cpm, decimal estimated)
        {
            var stat = new BidStat(new BidStatKey(20261209, "sa", "rubicon", "top-banner", "728x90", outcome, cpm, reason));
            stat.Add(1, estimated);
            return stat;
        }
        stats.Add(Make("lost", "lost-google", 0.4m, 30m));
        stats.Add(Make("lost", "lost-other", 0.4m, 5m));
        var row = Measurement.Build(Stats(), stats, 20261203, 20261209).Bidders.Single();
        row.LostGoogle.ShouldBe(30m);
        row.LostOther.ShouldBe(5m);
    }
}
