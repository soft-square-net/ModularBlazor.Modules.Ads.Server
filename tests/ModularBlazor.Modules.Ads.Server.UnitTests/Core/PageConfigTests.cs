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

public class PlacedSlotsTests
{
    private static AdsSettings On => AdsSettings.Starter() with
    {
        Enabled = true, GamNetworkCode = "1234567", AdSensePublisherId = "ca-pub-1234567890123456"
    };

    private static PlacedSlot P(string code, string place, int? after = null) => new(code, place, after);

    private static PageConfig Page(AdsSettings settings, params PlacedSlot[] placed) =>
        PageConfigBuilder.Build(settings, "p1", "sports", "ar", false, placed).Config!;

    [Fact]
    public void Without_placed_the_answer_is_the_same_as_before_and_has_no_new_fields()
    {
        var without = PageConfigBuilder.Build(On, "p1", "sports", "ar", false).Config!;
        without.Rejected.ShouldBeNull();
        without.Slots.ShouldAllBe(s => s.Placed == null);
        without.Slots.Select(s => s.Id).ShouldBe(["top-banner", "in-article-1", "in-article-2", "in-article-3", "mobile-anchor"]);
        var json = System.Text.Json.JsonSerializer.Serialize(without, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        json.ShouldNotContain("placed");
        json.ShouldNotContain("rejected");
        System.Text.Json.JsonSerializer.Serialize(PageConfigBuilder.Build(On, "p1", "sports", "ar", false, []).Config,
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)).ShouldBe(json);
    }

    [Fact]
    public void A_placed_kind_wins_over_the_rule_and_other_kinds_still_follow_the_rule()
    {
        var config = Page(On, P("top-banner", "ad-slot-3"));
        config.Slots.Select(s => s.Id).ShouldBe(["in-article-1", "in-article-2", "in-article-3", "mobile-anchor", "ad-slot-3"]);
        var placed = config.Slots.Last();
        placed.Placed.ShouldBe(true);
        placed.Type.ShouldBe(SlotKinds.TopBanner);
        placed.AdUnit.ShouldBe("/1234567/sports/top");
        placed.Sizes.Select(z => z.MinWidth).ShouldBe([0, 768]);
        config.Rejected.ShouldBeEmpty();
    }

    [Fact]
    public void A_placed_in_article_slot_keeps_its_paragraph_and_replaces_every_rule_in_article_slot()
    {
        var config = Page(On, P("in-article", "ad-slot-5", 4), P("in-article", "ad-slot-6"));
        config.Slots.Select(s => (s.Id, s.After)).ShouldBe([("top-banner", (int?)null), ("mobile-anchor", null), ("ad-slot-5", 4), ("ad-slot-6", null)]);
    }

    [Fact]
    public void Rail_and_between_come_only_from_a_design_and_the_anchor_is_closable()
    {
        var rule = On with { Sections = [new SectionRule { Section = "*", Slots = ["top-banner", "rail", "between"] }] };
        PageConfigBuilder.Build(rule, null, null, "ar", false).Config!.Slots.Select(s => s.Id).ShouldBe(["top-banner"]);
        var config = Page(On, P("rail", "r1"), P("between", "b1"), P("mobile-anchor", "a1"));
        config.Slots.Where(s => s.Placed == true).Select(s => (s.Id, s.Type, s.Closable)).ShouldBe(
            [("r1", "rail", (bool?)null), ("b1", "between", null), ("a1", "mobile-anchor", true)]);
        config.Slots.Single(s => s.Id == "r1").Reserve.ShouldBe(new Reserve(0, 600));
        // the rule's anchor is replaced by the placed one
        config.Slots.Count(s => s.Type == SlotKinds.MobileAnchor).ShouldBe(1);
    }

    [Fact]
    public void Unknown_and_non_placeable_codes_are_rejected_not_fatal()
    {
        var settings = On with { Slots = [.. On.Slots.Select(s => s.Code == "between" ? s with { Placeable = false } : s)] };
        var config = Page(settings, P("nope", "x1"), P("between", "x2"), P("rail", "x3"));
        config.Rejected.ShouldBe([new PlacedRejection("x1", "unknown-slot"), new PlacedRejection("x2", "unknown-slot")]);
        config.Slots.Single(s => s.Placed == true).Id.ShouldBe("x3");
    }

    [Fact]
    public void A_rejected_slot_does_not_override_the_rules_kind()
    {
        var config = Page(On, P("nope", "x1"));
        config.Slots.Select(s => s.Id).ShouldBe(["top-banner", "in-article-1", "in-article-2", "in-article-3", "mobile-anchor"]);
    }

    [Fact]
    public void More_than_the_policys_limit_are_dropped_and_reported_in_order()
    {
        var settings = On with { Placement = new PlacementPolicy { MaxPlacedPerPage = 2 } };
        var config = Page(settings, P("between", "b1"), P("between", "b2"), P("between", "b3"), P("between", "b4"));
        config.Slots.Where(s => s.Placed == true).Select(s => s.Id).ShouldBe(["b1", "b2"]);
        config.Rejected.ShouldBe([new PlacedRejection("b3", "limit"), new PlacedRejection("b4", "limit")]);
    }

    [Fact]
    public void The_default_limit_is_six()
    {
        var places = Enumerable.Range(1, 8).Select(i => P("between", $"b{i}")).ToArray();
        var config = Page(On with { Sections = [new SectionRule { Section = "*", Slots = [] }] }, places);
        config.Slots.Count(s => s.Placed == true).ShouldBe(6);
        config.Rejected!.Select(r => r.Place).ShouldBe(["b7", "b8"]);
    }

    [Fact]
    public void A_second_top_banner_rail_or_anchor_and_extra_in_article_slots_are_refused()
    {
        var config = Page(On, P("top-banner", "t1"), P("top-banner", "t2"), P("rail", "r1"), P("rail", "r2"),
            P("in-article", "i1", 2), P("in-article", "i2", 4), P("in-article", "i3", 6), P("in-article", "i4", 8));
        config.Rejected.ShouldBe([
            new PlacedRejection("t2", "kind-limit"), new PlacedRejection("r2", "kind-limit"), new PlacedRejection("i4", "in-article-max")]);
    }

    [Fact]
    public void The_same_marker_twice_keeps_the_first_and_a_rule_slots_id_is_not_taken()
    {
        var config = Page(On, P("between", "b1"), P("rail", "b1"), P("between", "mobile-anchor"));
        config.Slots.Where(s => s.Id == "b1").Single().Type.ShouldBe("between");
        config.Rejected.ShouldBe([new PlacedRejection("b1", "duplicate"), new PlacedRejection("mobile-anchor", "duplicate")]);
        config.Slots.Count(s => s.Id == "mobile-anchor").ShouldBe(1);
    }

    [Fact]
    public void Section_off_post_off_and_ads_off_still_answer_no_ads_with_placed_slots()
    {
        var placed = new[] { P("rail", "r1") };
        var obits = On with { Sections = [.. On.Sections, new SectionRule { Section = "obits", Off = true }] };
        PageConfigBuilder.Build(obits, "p1", "obits", "ar", false, placed).Reason.ShouldBe(NoAdsReason.SectionOff);
        PageConfigBuilder.Build(On, "p1", null, "ar", true, placed).Reason.ShouldBe(NoAdsReason.PostOff);
        PageConfigBuilder.Build(AdsSettings.Starter(), "p1", null, "ar", false, placed).Reason.ShouldBe(NoAdsReason.Off);
    }

    [Fact]
    public void A_design_alone_can_fill_a_section_whose_rule_has_no_slots()
    {
        var settings = On with { Sections = [new SectionRule { Section = "*", Slots = [] }] };
        PageConfigBuilder.Build(settings, null, null, "ar", false).Reason.ShouldBe(NoAdsReason.NoSlots);
        Page(settings, P("rail", "r1")).Slots.Select(s => s.Id).ShouldBe(["r1"]);
    }

    [Fact]
    public void Prebid_parameters_follow_the_placed_slot_types()
    {
        var bidder = new Bidder { Code = "appnexus", Enabled = true, Mode = "client", Params = new Dictionary<string, string>
        {
            ["rail"] = "{\"placementId\":1}", ["top-banner"] = "{\"placementId\":2}", ["in-article"] = "{\"placementId\":3}"
        } };
        var settings = On with { Prebid = new PrebidSettings { Enabled = true, Bidders = [bidder] } };
        var without = PageConfigBuilder.Build(settings, null, null, "ar", false).Config!.Prebid!;
        without.Bidders.Single().Params.Keys.ShouldBe(["top-banner", "in-article"], ignoreOrder: true);
        var with = Page(settings, P("rail", "r1"), P("top-banner", "t1")).Prebid!;
        with.Bidders.Single().Params.Keys.ShouldBe(["top-banner", "in-article", "rail"], ignoreOrder: true);
    }

    [Theory]
    [InlineData("top-banner@ad-slot-3", "top-banner", "ad-slot-3", null)]
    [InlineData("in-article@ad-slot-5~4", "in-article", "ad-slot-5", 4)]
    [InlineData("a_b@c_d~50", "a_b", "c_d", 50)]
    public void A_placed_value_parses(string value, string code, string place, int? after)
    {
        PlacedSlot.TryParse(value, out var slot).ShouldBeTrue();
        slot.ShouldBe(new PlacedSlot(code, place, after));
    }

    [Theory]
    [InlineData("")] [InlineData("top-banner")] [InlineData("@x")] [InlineData("a@")] [InlineData("a@b~")] [InlineData("a@b~0")]
    [InlineData("a@b~51")] [InlineData("a@b~-1")] [InlineData("a@b~x")] [InlineData("a b@c")] [InlineData("a@b c")] [InlineData("a@b@c")]
    [InlineData("a@b~1~2")] [InlineData("a.b@c")]
    public void A_bad_placed_value_does_not_parse(string value) => PlacedSlot.TryParse(value, out _).ShouldBeFalse();
}
