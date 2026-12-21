using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModularBlazor.Modules.Ads.Server.Core.Campaigns;
using ModularBlazor.Modules.Ads.Server.Core.House;
using ModularBlazor.Modules.Ads.Server.Core.Pages;
using ModularBlazor.Modules.Ads.Server.Core.Prebid;
using ModularBlazor.Modules.Ads.Server.Core.Settings;
using ModularBlazor.Modules.Ads.Server.Core.Video;
using Shouldly;
using Xunit;

namespace ModularBlazor.Modules.Ads.Server.UnitTests.Core;

/// <summary>Video ads: which rule a video gets, who fills each break, and what the player is told.</summary>
public class VideoPlanTests
{
    private const int Today = 20270303;
    private static readonly DateTimeOffset Now = TestClock.Start;

    private static readonly VideoBreak Pre = new();
    private static readonly VideoBreak Mid = new() { At = "50%" };
    private static readonly VideoBreak Post = new() { At = "end" };
    private static readonly VideoBreak Overlay = new() { At = "0:30", Slot = "video-overlay", Seconds = 15 };

    private static VideoRule Rule(string section, int min, params VideoBreak[] breaks) => new() { Section = section, MinSeconds = min, Breaks = breaks };

    private static AdsSettings Settings(VideoSettings? video = null) => AdsSettings.Starter() with
    {
        Enabled = true, GamNetworkCode = "1234567", AdSensePublisherId = "ca-pub-1234567890123456",
        Video = video ?? new VideoSettings { Enabled = true, Rules = [Rule("*", 0, Pre, Mid, Post, Overlay)] }
    };

    private static T WithId<T>(T entity, int id) where T : class
    {
        for (var type = entity.GetType(); type is not null; type = type.BaseType)
            if (type.GetProperty("Id", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly) is { } property)
            {
                property.SetMethod!.Invoke(entity, [id]);
                return entity;
            }
        throw new InvalidOperationException("no Id");
    }

    /// <summary>A campaign with one approved picture; its creative's id is ten times the campaign's.</summary>
    private static HouseCandidate Candidate(int id, bool sponsor = false, decimal cpm = 100m, int width = 1280, int height = 720, string[]? slots = null,
        string image = "https://cdn.example.com/a.png")
    {
        var data = new CampaignData
        {
            AdvertiserId = 1, Name = "Dates", Pricing = sponsor ? "sponsorship" : "cpm", From = "2027-03-01", To = "2027-03-10",
            FlatPrice = sponsor ? 5000 : null, FlatCurrency = sponsor ? "USD" : null,
            Prices = sponsor ? [] : [new TierPrice { Tier = "eg", Amount = cpm, Currency = "EGP" }, new TierPrice { Tier = "sa", Amount = cpm, Currency = "SAR" }],
            Targeting = new CampaignTargeting { SlotTypes = slots ?? [] }
        };
        var creative = WithId(Creative.Create(id, new CreativeData
        {
            Kind = "image", Width = width, Height = height, Alt = "Dates", ImageUrl = image, ClickUrl = "https://example.com/go"
        }, "u1", Now), id * 10);
        creative.Approve("u2", Now);
        return HouseCandidate.Of(WithId(Campaign.Create(data, Settings(), "u1", Now), id), [creative], 0);
    }

    private static HouseContext Ctx(string? country = "SA", AdsSettings? settings = null, string? section = "sports", bool postOff = false) =>
        new(settings ?? Settings(), section, "ar", postOff, true, null, country, Today);

    private static VideoPlan? Plan(HouseContext ctx, params HouseCandidate[] candidates) => VideoPlanBuilder.Build(ctx, candidates, 600);

    [Fact]
    public void Without_our_own_ads_google_gets_every_break_that_stops_the_video_and_an_overlay_is_left_out()
    {
        var plan = Plan(Ctx())!;
        plan.Breaks.Select(b => (b.Id, b.Offset, b.Kind, b.Filled)).ShouldBe([
            ("pre", "start", "linear", "auction"), ("mid-1", "50%", "linear", "auction"), ("post", "end", "linear", "auction")]);
        plan.Breaks.ShouldAllBe(b => b.Ads.Count == 1 && b.Ads[0].Type == "ima");
    }

    [Fact]
    public void Our_own_ad_stands_behind_google_and_plays_only_when_google_cannot()
    {
        var pre = Plan(Ctx(), Candidate(1))!.Breaks[0];
        pre.Filled.ShouldBe("auction");
        pre.Ads.Select(a => (a.Id, a.Type, a.FallbackOnly)).ShouldBe([("google", "ima", null), ("video:10", "image", true)]);
    }

    [Fact]
    public void A_sponsorship_fills_all_the_breaks_it_booked_with_no_google()
    {
        var plan = Plan(Ctx(), Candidate(1, sponsor: true, slots: ["video"]), Candidate(2))!;
        plan.Breaks.Count.ShouldBe(3);
        foreach (var brk in plan.Breaks)
        {
            brk.Filled.ShouldBe("sponsor");
            var ad = brk.Ads.ShouldHaveSingleItem();
            (ad.Id, ad.FallbackOnly, ad.Duration, ad.Label).ShouldBe(("video:10", null, 8, "إعلان"));
        }
    }

    [Fact]
    public void Where_house_always_wins_the_campaigns_take_turns_before_one_repeats()
    {
        var plan = Plan(Ctx("EG"), Candidate(1, cpm: 200), Candidate(2, cpm: 100))!;
        plan.Breaks.ShouldAllBe(b => b.Filled == "house" && b.Ads.Count == 1);
        plan.Breaks.Select(b => b.Ads[0].Id).ShouldBe(["video:10", "video:20", "video:10"]);
    }

    [Fact]
    public void With_google_off_a_break_is_ours_or_not_there()
    {
        var off = Settings() with { Video = Settings().Video with { Google = false } };
        Plan(Ctx(settings: off)).ShouldBeNull();
        Plan(Ctx(settings: off), Candidate(1))!.Breaks.ShouldAllBe(b => b.Filled == "house" && b.Ads.Single().Type == "image");
    }

    [Fact]
    public void An_overlay_is_ours_only_and_stays_as_long_as_its_rule_says()
    {
        var overlay = Plan(Ctx(), Candidate(3, width: 468, height: 60))!.Breaks.Single(b => b.Kind == "overlay");
        (overlay.Id, overlay.Offset, overlay.Duration, overlay.Filled).ShouldBe(("overlay-1", "0:30", 15, "house"));
        (overlay.Ads.Single().Id, overlay.Ads.Single().Duration).ShouldBe(("video-overlay:30", 15));
    }

    [Theory]
    [InlineData(320, 50)] // smaller than the break's sizes: fits a page slot, not a whole video
    [InlineData(300, 250)]
    public void A_page_banner_never_fills_a_break_that_stops_the_video(int width, int height) =>
        Plan(Ctx("EG"), Candidate(1, width: width, height: height, slots: ["video"]))!.Breaks.ShouldAllBe(b => b.Filled == "auction" && b.Ads.Count == 1);

    [Fact]
    public void A_direct_deal_keeps_our_ads_out_and_leaves_the_break_to_ad_manager()
    {
        var settings = Settings() with
        {
            Prebid = Settings().Prebid with { Deals = [new Deal { Id = "d1", Kind = DealKinds.Direct, DealId = "GAM-1", SlotTypes = ["video"] }] }
        };
        Plan(Ctx("EG", settings), Candidate(1), Candidate(2, sponsor: true))!.Breaks.ShouldAllBe(b => b.Filled == "auction" && b.Ads.Count == 1);
    }

    [Fact]
    public void No_plan_when_ads_or_video_ads_are_off_or_the_post_or_the_section_has_none()
    {
        Plan(Ctx(settings: Settings() with { Enabled = false })).ShouldBeNull();
        Plan(Ctx(settings: Settings() with { Video = Settings().Video with { Enabled = false } })).ShouldBeNull();
        Plan(Ctx(postOff: true)).ShouldBeNull();
        Plan(Ctx(settings: Settings() with { Sections = [new SectionRule { Section = "sports", Off = true }] })).ShouldBeNull();
        Plan(Ctx(settings: Settings(new VideoSettings { Enabled = true, Rules = [Rule("*", 0, Pre), new VideoRule { Section = "sports", Off = true }] }))).ShouldBeNull();
        Plan(Ctx(settings: Settings(new VideoSettings { Enabled = true }))).ShouldBeNull();
    }

    [Theory]
    [InlineData("sports", 600.0, "50%")]     // the section's rule for long videos
    [InlineData("sports", 180.0, "50%")]     // from exactly its length
    [InlineData("sports", 60.0, "end")]      // too short for it: the section's other rule
    [InlineData("sports", null, "end")]      // unknown length or live
    [InlineData("culture", 600.0, "start")]  // no rule of its own
    [InlineData(null, 600.0, "start")]
    public void The_most_specific_rule_the_video_is_long_enough_for_applies(string? section, double? seconds, string at)
    {
        var video = new VideoSettings { Rules = [Rule("*", 0, Pre), Rule("sports", 180, Mid), Rule("sports", 0, Post)] };
        video.RuleFor(section, seconds)!.Breaks.Single().At.ShouldBe(at);
    }

    [Fact]
    public void A_section_whose_only_rule_is_for_longer_videos_falls_back_to_the_rule_for_all()
    {
        var video = new VideoSettings { Rules = [Rule("*", 0, Pre), Rule("sports", 180, Mid)] };
        video.RuleFor("sports", 60)!.Section.ShouldBe("*");
    }

    [Fact]
    public void The_google_tag_names_the_unit_the_sizes_and_the_targeting_and_nothing_can_break_out_of_it()
    {
        var type = AdsSettings.VideoSlots()[0];
        var tag = VideoPlanBuilder.GoogleTag(Ctx(), type, "start", "abc-1", "https://news.example.com/a?b=1&vpos=x");
        tag.ShouldStartWith("https://pubads.g.doubleclick.net/gampad/ads?iu=%2F1234567%2Fsports%2Fvideo&sz=640x360%7C1280x720%7C1920x1080&");
        tag.ShouldContain("&vpos=preroll&cust_params=section%3Dsports%26lang%3Dar%26post%3Dabc-1&");
        tag.ShouldContain("&description_url=https%3A%2F%2Fnews.example.com%2Fa%3Fb%3D1%26vpos%3Dx&");
        tag.ShouldEndWith("&correlator=[CACHEBUSTING]");
        VideoPlanBuilder.GoogleTag(Ctx(), type, "1:30").ShouldContain("vpos=midroll");
    }

    [Fact]
    public void Not_skippable_is_written_as_null_because_the_player_takes_a_missing_value_as_five_seconds()
    {
        string Json(VideoPolicy policy) => JsonSerializer.Serialize(
            Plan(Ctx(settings: Settings() with { Video = Settings().Video with { Policy = policy } })), AdsSettingsJson.Options); // options that leave nulls out
        var policy = JsonNode.Parse(Json(new VideoPolicy { Skippable = false }))!["policy"]!.AsObject();
        policy.ContainsKey("skipAfter").ShouldBeTrue();
        policy["skipAfter"].ShouldBeNull();
        JsonNode.Parse(Json(new VideoPolicy { SkipAfter = 7 }))!["policy"]!["skipAfter"]!.GetValue<int>().ShouldBe(7);
    }

    [Fact]
    public void A_picture_in_storage_goes_through_the_site() =>
        Plan(Ctx("EG"), Candidate(1, image: "/api/storage/public/acme/0190-ab/dates.png"))!.Breaks[0].Ads[0].Src.ShouldBe("/_ads/media/10");

    // The settings.

    [Fact]
    public void The_starter_has_the_video_slot_types_and_video_ads_off_and_an_older_document_reads_as_off()
    {
        var starter = AdsSettings.Starter();
        starter.Slots.Select(s => s.Kind).ShouldContain("video");
        starter.Slots.Select(s => s.Kind).ShouldContain("video-overlay");
        starter.Video.Enabled.ShouldBeFalse();
        AdsSettingsJson.Read("""{ "enabled": true }""").Video.Enabled.ShouldBeFalse();
        Settings().Validate().ShouldBeEmpty();
        var read = AdsSettingsJson.Read(AdsSettingsJson.Write(Settings() with { Video = Settings().Video with { Policy = new VideoPolicy { Skippable = false } } }));
        read.Video.Policy.Skippable.ShouldBeFalse();
        read.Video.Rules.Single().Breaks.Select(b => b.At).ShouldBe(["start", "50%", "end", "0:30"]);
    }

    [Theory]
    [InlineData("start", true)]
    [InlineData("end", true)]
    [InlineData("1%", true)]
    [InlineData("99%", true)]
    [InlineData("1:30", true)]
    [InlineData("95:00", true)]
    [InlineData("1:05:00", true)]
    [InlineData("0%", false)]
    [InlineData("100%", false)]
    [InlineData("0:00", false)]
    [InlineData("00:00:00", false)]
    [InlineData("90", false)]
    [InlineData("1:75", false)]
    [InlineData("-1:30", false)]
    [InlineData("middle", false)]
    [InlineData("", false)]
    public void A_break_is_at_the_start_the_end_a_time_or_a_share(string at, bool valid) =>
        Settings(new VideoSettings { Rules = [Rule("*", 0, new VideoBreak { At = at })] }).Validate().Count.ShouldBe(valid ? 0 : 1);

    public static TheoryData<string, VideoSettings> Refused => new()
    {
        { "not a video slot type", new VideoSettings { Rules = [Rule("*", 0, new VideoBreak { Slot = "top-banner" })] } },
        { "not a video slot type", new VideoSettings { Rules = [Rule("*", 0, new VideoBreak { Slot = "gone" })] } },
        { "an overlay needs a time inside", new VideoSettings { Rules = [Rule("*", 0, Overlay with { At = "start" })] } },
        { "an overlay stays", new VideoSettings { Rules = [Rule("*", 0, Overlay with { Seconds = 1 })] } },
        { "two breaks at start", new VideoSettings { Rules = [Rule("*", 0, Pre, Pre)] } },
        { "add a break", new VideoSettings { Rules = [Rule("*", 0)] } },
        { "at most 20 breaks", new VideoSettings { Rules = [Rule("*", 0, [.. Enumerable.Range(1, 21).Select(i => new VideoBreak { At = $"{i}%" })])] } },
        { "more than one rule for videos from 60", new VideoSettings { Rules = [Rule("a", 60, Pre), Rule("a", 60, Mid)] } },
        { "a term id", new VideoSettings { Rules = [Rule("a b", 0, Pre)] } },
        { "a picture stays 3", new VideoSettings { ImageSeconds = 1 } },
        { "it would never play", new VideoSettings { ImageSeconds = 20, Policy = new VideoPolicy { Skippable = false, MaxNonSkippable = 15 } } },
        { "the time between two breaks", new VideoSettings { Policy = new VideoPolicy { MinGap = -1 } } }
    };

    [Theory]
    [MemberData(nameof(Refused))]
    public void Settings_that_make_no_sense_are_refused(string because, VideoSettings video) =>
        Settings(video).Validate().ShouldHaveSingleItem().ShouldContain(because);

    // Video slot types stay out of the page.

    [Fact]
    public void A_page_never_gets_a_video_slot_not_by_a_rule_nor_by_a_design_nor_in_the_banner_auction()
    {
        var settings = Settings() with
        {
            Slots = [.. AdsSettings.Starter().Slots.Select(s => s with { Placeable = true })],
            Sections = [new SectionRule { Slots = ["top-banner", "video"] }],
            Prebid = Settings().Prebid with { Enabled = true, PbsUrl = "https://pbs.example.com", AccountId = "ads", Bidders = [new Bidder { Code = "rubicon", Enabled = true, Params = new Dictionary<string, string> { ["*"] = "{\"zoneId\":1}" } }] }
        };
        var (config, _) = PageConfigBuilder.Build(settings, null, "sports", "ar", false, [new PlacedSlot("video", "p1")]);
        config!.Slots.Select(s => s.Type).ShouldBe(["top-banner"]);
        config.Rejected!.Single().Reason.ShouldBe(PlacedReasons.UnknownSlot);
        config.Prebid!.Bidders.Single().Params.Keys.ShouldBe(["top-banner"]);
    }

    [Theory]
    [InlineData("video:12", true, "video", 12)]
    [InlineData("video-overlay:7", true, "video-overlay", 7)]
    [InlineData("google", false, "", 0)]
    [InlineData(":12", false, "", 0)]
    [InlineData("video:", false, "", 0)]
    [InlineData("video:-1", false, "", 0)]
    [InlineData("video:0", false, "", 0)]
    [InlineData(null, false, "", 0)]
    public void An_ad_id_says_the_slot_type_and_the_creative(string? id, bool ok, string slot, int creative)
    {
        VideoAdId.TryParse(id, out var s, out var c).ShouldBe(ok);
        if (ok) (s, c).ShouldBe((slot, creative));
    }
}
