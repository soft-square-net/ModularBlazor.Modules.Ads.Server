using ModularBlazor.Modules.Ads.Server.Core.Pages;
using ModularBlazor.Modules.Ads.Server.Core.Settings;
using Shouldly;
using Xunit;

namespace ModularBlazor.Modules.Ads.Server.UnitTests.Core;

public class PageConfigTests
{
    private static AdsSettings On => AdsSettings.Starter() with
    {
        Enabled = true, GamNetworkCode = "1234567", AdSensePublisherId = "ca-pub-1234567890123456"
    };

    [Fact]
    public void Off_unconfigured_post_off_and_section_off_pages_have_no_ads()
    {
        PageConfigBuilder.Build(AdsSettings.Starter(), "p1", null, "ar", false).Reason.ShouldBe(NoAdsReason.Off);
        PageConfigBuilder.Build(On with { GamNetworkCode = null }, "p1", null, "ar", false).Reason.ShouldBe(NoAdsReason.NotConfigured);
        PageConfigBuilder.Build(On, "p1", null, "ar", postOff: true).Reason.ShouldBe(NoAdsReason.PostOff);
        var obits = On with { Sections = [.. On.Sections, new SectionRule { Section = "obits", Off = true }] };
        PageConfigBuilder.Build(obits, "p1", "obits", "ar", false).Reason.ShouldBe(NoAdsReason.SectionOff);
    }

    [Fact]
    public void The_starter_page_has_a_top_banner_three_in_article_slots_and_an_anchor()
    {
        var (config, reason) = PageConfigBuilder.Build(On, "abc123", "sports", "ar-EG", false);
        reason.ShouldBeNull();
        config!.Gpt.NetworkCode.ShouldBe("1234567");
        config.Cmp.ShouldBe(new CmpConfig("google", "ca-pub-1234567890123456"));
        config.Label["ar"].ShouldBe("إعلان");
        config.Targeting.ShouldBe(new Dictionary<string, string> { ["section"] = "sports", ["lang"] = "ar", ["post"] = "abc123" });
        config.Slots.Select(s => s.Id).ShouldBe(["top-banner", "in-article-1", "in-article-2", "in-article-3", "mobile-anchor"]);
        config.Slots[0].AdUnit.ShouldBe("/1234567/sports/top");
        config.Slots.Where(s => s.Type == SlotKinds.InArticle).Select(s => s.After).ShouldBe([4, 8, 12]);
        config.Slots.Single(s => s.Type == SlotKinds.MobileAnchor).Closable.ShouldBe(true);
        config.Slots[0].Sizes.Select(s => s.MinWidth).ShouldBe([0, 768]);
        config.Slots[0].Sizes[1].Sizes[0].ShouldBe([728, 90]);
    }

    [Fact]
    public void A_page_without_a_section_uses_the_general_ad_unit_and_odd_ids_are_not_targeted()
    {
        var (config, _) = PageConfigBuilder.Build(On, "bad id!", null, null, false);
        config!.Slots[0].AdUnit.ShouldBe("/1234567/general/top");
        config.Targeting.ContainsKey("post").ShouldBeFalse();
        config.Targeting["lang"].ShouldBe("ar");
    }

    [Fact]
    public void Section_rules_pick_slots_and_spacing()
    {
        var settings = On with
        {
            Sections = [.. On.Sections, new SectionRule { Section = "opinion", Slots = ["in-article"], InArticleEvery = 2, InArticleMax = 2 }]
        };
        var (config, _) = PageConfigBuilder.Build(settings, null, "opinion", "en", false);
        config!.Slots.Select(s => (s.Id, s.After)).ShouldBe([("in-article-1", (int?)2), ("in-article-2", (int?)4)]);
    }
}
