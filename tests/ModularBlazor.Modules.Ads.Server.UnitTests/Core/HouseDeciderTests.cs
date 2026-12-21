using System.Reflection;
using ModularBlazor.Modules.Ads.Server.Core.Campaigns;
using ModularBlazor.Modules.Ads.Server.Core.House;
using ModularBlazor.Modules.Ads.Server.Core.Pages;
using ModularBlazor.Modules.Ads.Server.Core.Settings;
using Shouldly;
using Xunit;

namespace ModularBlazor.Modules.Ads.Server.UnitTests.Core;

/// <summary>The order of winners for a house slot: ads off, deal, sponsorship, house country, no auction, else the auction.</summary>
public class HouseDeciderTests
{
    private const int Today = 20270303;
    private static readonly DateTimeOffset Now = TestClock.Start;
    private static readonly AdsSettings Settings = AdsSettings.Starter() with { Enabled = true, GamNetworkCode = "1234567" };

    private static T WithId<T>(T entity, int id) where T : class
    {
        for (var type = entity.GetType(); type is not null; type = type.BaseType)
            if (type.GetProperty("Id", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly) is { } property)
            {
                (property.SetMethod ?? throw new InvalidOperationException("Id has no setter")).Invoke(entity, [id]);
                return entity;
            }
        throw new InvalidOperationException("no Id");
    }

    private static CampaignData CpmData(string tier = "eg", decimal amount = 100m, string currency = "EGP", CampaignTargeting? targeting = null,
        long? goal = 1000, bool even = false, string from = "2027-03-01", string to = "2027-03-10", string status = "active") => new()
    {
        AdvertiserId = 1, Name = "Dates", Pricing = "cpm", From = from, To = to, Status = status,
        Prices = [new TierPrice { Tier = tier, Amount = amount, Currency = currency }],
        Targeting = targeting ?? new CampaignTargeting(), ImpressionGoal = goal, EvenPacing = even
    };

    private static CampaignData SponsorData(CampaignTargeting? targeting = null, string from = "2027-03-01", string to = "2027-03-10", string status = "active") => new()
    {
        AdvertiserId = 1, Name = "Sponsor", Pricing = "sponsorship", From = from, To = to, FlatPrice = 5000, FlatCurrency = "USD",
        Targeting = targeting ?? new CampaignTargeting(), Status = status
    };

    private static CreativeData Image(int width = 300, int height = 250) => new()
    {
        Kind = "image", Width = width, Height = height, Alt = "Dates", ImageUrl = "https://cdn.example.com/a.png", ClickUrl = "https://example.com/go"
    };

    private static CreativeData Native() => new()
    {
        Kind = "native", Title = "Fresh dates", SponsorName = "Tamr Co", ImageUrl = "https://cdn.example.com/n.png", ClickUrl = "https://example.com/go"
    };

    private static Creative Approved(int id, CreativeData data, int campaign = 1)
    {
        var creative = WithId(Creative.Create(campaign, data, "u1", Now), id);
        creative.Approve("u2", Now);
        return creative;
    }

    private static HouseCandidate Candidate(int id, CampaignData data, long shown = 0, params Creative[] creatives)
    {
        var campaign = WithId(Campaign.Create(data, Settings, "u1", Now), id);
        creatives = creatives.Length > 0 ? creatives : [Approved(id * 10, Image(), id)];
        return HouseCandidate.Of(campaign, creatives, shown);
    }

    private static HouseContext Ctx(string? country = "EG", bool auction = true, string? section = "sports", string? lang = "ar", string? device = "mobile",
        bool postOff = false, AdsSettings? settings = null) =>
        new(settings ?? Settings, section, lang, postOff, auction, device, country, Today);

    private static readonly HouseSlot InArticle = new("in-article-1", "in-article");
    private static readonly HouseSlot Top = new("top-banner", "top-banner");

    private static HouseDecision Decide(HouseContext ctx, HouseSlot slot, params HouseCandidate[] candidates) => HouseDecider.Decide(ctx, slot, candidates);

    [Fact]
    public void Nothing_to_show_is_a_bid()
    {
        Decide(Ctx(), InArticle).Outcome.ShouldBe("bid");
        Decide(Ctx(), new HouseSlot("x", "unknown-type"), Candidate(1, CpmData())).Outcome.ShouldBe("bid");
    }

    [Fact]
    public void Ads_off_for_the_post_beats_everything()
    {
        var sponsor = Candidate(1, SponsorData());
        var cpm = Candidate(2, CpmData());
        Decide(Ctx(postOff: true), InArticle, sponsor, cpm).Outcome.ShouldBe("bid");
        Decide(Ctx(postOff: false), InArticle, sponsor, cpm).Outcome.ShouldBe("sponsor");
    }

    [Fact]
    public void Ads_off_for_the_site_is_a_bid()
    {
        var off = Settings with { Enabled = false };
        Decide(Ctx(settings: off), InArticle, Candidate(1, SponsorData())).Outcome.ShouldBe("bid");
    }

    private static AdsSettings WithDeal(Deal deal) => Settings with { Prebid = Settings.Prebid with { Deals = [deal] } };

    private static Deal Direct(string[]? slots = null, string[]? sections = null, string? from = null, string? to = null, bool enabled = true) =>
        new() { Id = "d1", Kind = DealKinds.Direct, DealId = "GAM-1", SlotTypes = slots ?? [], Sections = sections ?? [], From = from, To = to, Enabled = enabled };

    [Fact]
    public void A_slot_held_by_a_direct_deal_is_left_to_the_auction_even_for_a_sponsorship()
    {
        var sponsor = Candidate(1, SponsorData());
        Decide(Ctx(settings: WithDeal(Direct(slots: ["in-article"]))), InArticle, sponsor).Outcome.ShouldBe("bid");
        // Another slot type, another section, another day, a disabled deal and an SSP deal do not hold the slot.
        Decide(Ctx(settings: WithDeal(Direct(slots: ["top-banner"]))), InArticle, sponsor).Outcome.ShouldBe("sponsor");
        Decide(Ctx(settings: WithDeal(Direct(sections: ["politics"]))), InArticle, sponsor).Outcome.ShouldBe("sponsor");
        Decide(Ctx(settings: WithDeal(Direct(sections: ["sports"]))), InArticle, sponsor).Outcome.ShouldBe("bid");
        Decide(Ctx(settings: WithDeal(Direct(to: "2027-03-02"))), InArticle, sponsor).Outcome.ShouldBe("sponsor");
        Decide(Ctx(settings: WithDeal(Direct(from: "2027-03-03", to: "2027-03-03"))), InArticle, sponsor).Outcome.ShouldBe("bid");
        Decide(Ctx(settings: WithDeal(Direct(enabled: false))), InArticle, sponsor).Outcome.ShouldBe("sponsor");
        var ssp = new Deal { Id = "d2", Kind = DealKinds.Ssp, Bidder = "rubicon", DealId = "SSP-1" };
        Decide(Ctx(settings: Settings with { Prebid = Settings.Prebid with { Deals = [ssp] } }), InArticle, sponsor).Outcome.ShouldBe("sponsor");
    }

    [Fact]
    public void A_sponsorship_booked_today_wins_before_any_country_or_consent_rule()
    {
        var sponsor = Candidate(1, SponsorData(new CampaignTargeting { SlotTypes = ["in-article"] }));
        var cpm = Candidate(2, CpmData());
        var decision = Decide(Ctx(country: "SA", auction: true), InArticle, cpm, sponsor);
        decision.Outcome.ShouldBe("sponsor");
        decision.CampaignId.ShouldBe(1);
        decision.Creative!.Id.ShouldBe(10);
        // The same sponsorship does not take the top banner it did not book.
        Decide(Ctx(country: "SA", auction: true), Top, cpm, sponsor).Outcome.ShouldBe("bid");
    }

    [Theory]
    [InlineData("2027-03-04", "2027-03-10", "active", false)] // starts tomorrow
    [InlineData("2027-03-01", "2027-03-02", "active", false)] // ended yesterday
    [InlineData("2027-03-03", "2027-03-03", "active", true)] // today only
    [InlineData("2027-03-01", "2027-03-10", "paused", false)]
    [InlineData("2027-03-01", "2027-03-10", "cancelled", false)]
    public void A_sponsorship_shows_only_on_its_active_days(string from, string to, string status, bool shown) =>
        Decide(Ctx(), InArticle, Candidate(1, SponsorData(from: from, to: to, status: status))).Outcome.ShouldBe(shown ? "sponsor" : "bid");

    [Fact]
    public void A_sponsorship_follows_its_section_tier_language_and_device()
    {
        static CampaignTargeting T(string[]? sections = null, string[]? tiers = null, string[]? languages = null, string[]? devices = null) =>
            new() { Sections = sections ?? [], Tiers = tiers ?? [], Languages = languages ?? [], Devices = devices ?? [] };

        Decide(Ctx(), InArticle, Candidate(1, SponsorData(T(sections: ["sports"])))).Outcome.ShouldBe("sponsor");
        Decide(Ctx(section: "politics"), InArticle, Candidate(1, SponsorData(T(sections: ["sports"])))).Outcome.ShouldBe("bid");
        Decide(Ctx(section: null), InArticle, Candidate(1, SponsorData(T(sections: ["sports"])))).Outcome.ShouldBe("bid");
        Decide(Ctx(country: "EG"), InArticle, Candidate(1, SponsorData(T(tiers: ["eg"])))).Outcome.ShouldBe("sponsor");
        Decide(Ctx(country: "SA"), InArticle, Candidate(1, SponsorData(T(tiers: ["eg"])))).Outcome.ShouldBe("bid");
        Decide(Ctx(lang: "ar-EG"), InArticle, Candidate(1, SponsorData(T(languages: ["ar"])))).Outcome.ShouldBe("sponsor");
        Decide(Ctx(lang: "en"), InArticle, Candidate(1, SponsorData(T(languages: ["ar"])))).Outcome.ShouldBe("bid");
        Decide(Ctx(lang: null), InArticle, Candidate(1, SponsorData(T(languages: ["ar"])))).Outcome.ShouldBe("bid");
        Decide(Ctx(device: "mobile"), InArticle, Candidate(1, SponsorData(T(devices: ["mobile"])))).Outcome.ShouldBe("sponsor");
        Decide(Ctx(device: "desktop"), InArticle, Candidate(1, SponsorData(T(devices: ["mobile"])))).Outcome.ShouldBe("bid");
        Decide(Ctx(device: null), InArticle, Candidate(1, SponsorData(T(devices: ["mobile"])))).Outcome.ShouldBe("bid");
    }

    [Fact]
    public void The_most_specific_sponsorship_wins_a_section_over_all_sections()
    {
        var all = Candidate(1, SponsorData(new CampaignTargeting { SlotTypes = ["in-article"] }));
        var sports = Candidate(2, SponsorData(new CampaignTargeting { SlotTypes = ["in-article"], Sections = ["sports"] }));
        Decide(Ctx(section: "sports"), InArticle, all, sports).CampaignId.ShouldBe(2);
        Decide(Ctx(section: "politics"), InArticle, all, sports).CampaignId.ShouldBe(1);
    }

    [Fact]
    public void A_slot_type_booking_wins_over_one_for_all_slot_types_and_then_the_older_booking()
    {
        var anyType = Candidate(1, SponsorData());
        var typed = Candidate(2, SponsorData(new CampaignTargeting { SlotTypes = ["in-article"] }));
        Decide(Ctx(), InArticle, anyType, typed).CampaignId.ShouldBe(2);
        var also = Candidate(3, SponsorData());
        Decide(Ctx(), InArticle, also, anyType).CampaignId.ShouldBe(1);
    }

    [Fact]
    public void In_a_house_country_a_cpm_campaign_wins_even_when_an_auction_may_run()
    {
        var cpm = Candidate(1, CpmData());
        var decision = Decide(Ctx(country: "EG", auction: true), InArticle, cpm);
        decision.Outcome.ShouldBe("house");
        decision.CampaignId.ShouldBe(1);
        Decide(Ctx(country: "eg", auction: true), InArticle, cpm).Outcome.ShouldBe("house");
    }

    [Fact]
    public void Outside_the_house_countries_the_auction_runs_when_it_may()
    {
        var sa = Candidate(1, CpmData(tier: "sa", amount: 20, currency: "SAR"));
        Decide(Ctx(country: "SA", auction: true), InArticle, sa).Outcome.ShouldBe("bid");
        Decide(Ctx(country: null, auction: true), InArticle, sa).Outcome.ShouldBe("bid");
    }

    [Fact]
    public void Without_consent_for_an_auction_the_best_cpm_campaign_fills_the_slot_anywhere()
    {
        var sa = Candidate(1, CpmData(tier: "sa", amount: 20, currency: "SAR"));
        Decide(Ctx(country: "SA", auction: false), InArticle, sa).Outcome.ShouldBe("house");
        // No country header at all: the default tier, which this campaign has no price for.
        Decide(Ctx(country: null, auction: false), InArticle, sa).Outcome.ShouldBe("bid");
        var row = Candidate(2, CpmData(tier: "row", amount: 1, currency: "USD"));
        Decide(Ctx(country: null, auction: false), InArticle, sa, row).CampaignId.ShouldBe(2);
    }

    [Fact]
    public void A_house_country_with_no_matching_campaign_still_goes_to_the_auction()
    {
        var other = Candidate(1, CpmData(tier: "sa", amount: 20, currency: "SAR"));
        Decide(Ctx(country: "EG", auction: true), InArticle, other).Outcome.ShouldBe("bid");
    }

    [Fact]
    public void A_cpm_campaign_follows_its_targeting_and_days()
    {
        var onlyTop = Candidate(1, CpmData(targeting: new CampaignTargeting { SlotTypes = ["top-banner"] }));
        Decide(Ctx(), InArticle, onlyTop).Outcome.ShouldBe("bid");
        Decide(Ctx(device: "desktop"), Top, onlyTop).Outcome.ShouldBe("house");
        Decide(Ctx(), InArticle, Candidate(2, CpmData(from: "2027-03-04"))).Outcome.ShouldBe("bid");
        Decide(Ctx(), InArticle, Candidate(3, CpmData(status: "paused"))).Outcome.ShouldBe("bid");
        Decide(Ctx(device: "desktop"), InArticle, Candidate(4, CpmData(targeting: new CampaignTargeting { Devices = ["mobile"] }))).Outcome.ShouldBe("bid");
    }

    [Fact]
    public void The_highest_price_in_dollars_wins()
    {
        var low = Candidate(1, CpmData(tier: "sa", amount: 20, currency: "SAR")); // 5.33 USD
        var high = Candidate(2, CpmData(tier: "sa", amount: 30, currency: "SAR")); // 8 USD
        Decide(Ctx(country: "SA", auction: false), InArticle, low, high).CampaignId.ShouldBe(2);
        HouseDecider.PriceUsd(Settings, high.Data, "sa").ShouldBe(8m);
        HouseDecider.PriceUsd(Settings, Candidate(3, CpmData(amount: 100, currency: "EGP")).Data, "eg").ShouldBe(2m);
        HouseDecider.PriceUsd(Settings, Candidate(4, CpmData(tier: "us", amount: 3, currency: "USD")).Data, "us").ShouldBe(3m);
    }

    [Fact]
    public void A_tier_without_a_price_or_a_rate_is_not_eligible()
    {
        var egp = Candidate(1, CpmData());
        HouseDecider.PriceUsd(Settings, egp.Data, "sa").ShouldBeNull();
        var noRate = Settings with { Prebid = Settings.Prebid with { Rates = [] } };
        HouseDecider.PriceUsd(noRate, egp.Data, "eg").ShouldBeNull();
        Decide(Ctx(settings: noRate), InArticle, egp).Outcome.ShouldBe("bid");
        // A rate-less tier does not block another campaign that is priced in dollars there.
        var usd = Candidate(2, CpmData(tier: "eg", amount: 1, currency: "EGP"));
        Decide(Ctx(settings: noRate), InArticle, egp, usd).Outcome.ShouldBe("bid");
    }

    [Fact]
    public void At_the_same_price_the_one_furthest_behind_even_pacing_goes_first()
    {
        // 10 days of 1000 views: by the end of day 3 each should have 300.
        var ahead = Candidate(1, CpmData(goal: 1000), shown: 250);
        var behind = Candidate(2, CpmData(goal: 1000), shown: 50);
        Decide(Ctx(), InArticle, ahead, behind).CampaignId.ShouldBe(2);
        HouseDecider.Deficit(Ctx(), behind).ShouldBe(250m);
        HouseDecider.Deficit(Ctx(), ahead).ShouldBe(50m);
        // Price still comes first.
        var dearer = Candidate(3, CpmData(amount: 120, goal: 1000), shown: 290);
        Decide(Ctx(), InArticle, ahead, behind, dearer).CampaignId.ShouldBe(3);
        // Equal in everything: the older campaign.
        Decide(Ctx(), InArticle, Candidate(5, CpmData(goal: 1000)), Candidate(4, CpmData(goal: 1000))).CampaignId.ShouldBe(4);
    }

    [Fact]
    public void A_campaign_whose_goal_is_met_stops_and_the_next_one_serves()
    {
        var done = Candidate(1, CpmData(amount: 200, goal: 1000), shown: 1000);
        var next = Candidate(2, CpmData(amount: 100, goal: 1000), shown: 0);
        Decide(Ctx(), InArticle, done, next).CampaignId.ShouldBe(2);
        Decide(Ctx(), InArticle, done).Outcome.ShouldBe("bid");
        HouseDecider.Spent(Ctx(), done).ShouldBeTrue();
    }

    [Fact]
    public void With_even_pacing_the_days_share_is_a_ceiling_and_without_it_only_the_goal_is()
    {
        var evenAhead = Candidate(1, CpmData(goal: 1000, even: true), shown: 300); // today's cumulative share is 300
        var looseAhead = Candidate(2, CpmData(goal: 1000, even: false), shown: 300);
        HouseDecider.Spent(Ctx(), evenAhead).ShouldBeTrue();
        HouseDecider.Spent(Ctx(), looseAhead).ShouldBeFalse();
        Decide(Ctx(), InArticle, evenAhead).Outcome.ShouldBe("bid");
        Decide(Ctx(), InArticle, looseAhead).Outcome.ShouldBe("house");
        HouseDecider.Spent(Ctx(), Candidate(3, CpmData(goal: 1000, even: true), shown: 299)).ShouldBeFalse();
        // Tomorrow the share grows.
        HouseDecider.Spent(Ctx() with { Today = 20270304 }, evenAhead).ShouldBeFalse();
    }

    [Fact]
    public void A_creative_of_the_exact_size_beats_one_that_only_fits()
    {
        var small = Approved(11, Image(300, 100), 1);
        var exact = Approved(12, Image(300, 250), 1);
        var decision = Decide(Ctx(), InArticle, Candidate(1, CpmData(), 0, small, exact));
        decision.Creative!.Id.ShouldBe(12);
        Decide(Ctx(), InArticle, Candidate(1, CpmData(), 0, small)).Creative!.Id.ShouldBe(11);
    }

    [Fact]
    public void A_creative_larger_than_every_size_of_the_slot_does_not_fit_and_the_next_campaign_is_tried()
    {
        var huge = Candidate(1, CpmData(amount: 200), 0, Approved(11, Image(970, 250), 1));
        var fits = Candidate(2, CpmData(amount: 100), 0, Approved(21, Image(300, 250), 2));
        Decide(Ctx(), InArticle, huge).Outcome.ShouldBe("bid");
        Decide(Ctx(), InArticle, huge, fits).CampaignId.ShouldBe(2);
    }

    [Fact]
    public void The_slot_sizes_follow_the_device_and_the_page_reported_size_is_a_limit()
    {
        var wide = Approved(11, Image(970, 90), 1);
        var candidate = Candidate(1, CpmData(), 0, wide);
        Decide(Ctx(device: "desktop"), Top, candidate).Creative!.Id.ShouldBe(11);
        Decide(Ctx(device: "mobile"), Top, candidate).Outcome.ShouldBe("bid"); // mobile sizes are 320 wide
        Decide(Ctx(device: null), Top, candidate).Creative!.Id.ShouldBe(11);
        // The page says its box is 728 wide: a 970 wide creative would overflow it.
        Decide(Ctx(device: "desktop"), Top with { Width = 728 }, candidate).Outcome.ShouldBe("bid");
        var exact = Approved(12, Image(728, 90), 1);
        Decide(Ctx(device: "desktop"), Top with { Width = 728, Height = 90 }, Candidate(1, CpmData(), 0, wide, exact)).Creative!.Id.ShouldBe(12);
    }

    [Fact]
    public void A_native_creative_fills_only_slot_types_that_flow_with_the_page()
    {
        var native = Approved(11, Native(), 1);
        var candidate = Candidate(1, CpmData(), 0, native);
        Decide(Ctx(), InArticle, candidate).Creative!.Id.ShouldBe(11);
        Decide(Ctx(), new HouseSlot("between-1", "between"), candidate).Outcome.ShouldBe("house");
        Decide(Ctx(), Top, candidate).Outcome.ShouldBe("bid");
        Decide(Ctx(), new HouseSlot("rail", "rail"), candidate).Outcome.ShouldBe("bid");
    }

    [Fact]
    public void Only_approved_creatives_are_candidates()
    {
        var campaign = WithId(Campaign.Create(CpmData(), Settings, "u1", Now), 1);
        var draft = WithId(Creative.Create(1, Image(), "u1", Now), 11);
        var rejected = WithId(Creative.Create(1, Image(), "u1", Now), 12);
        rejected.Reject("no", "u2", Now);
        var approved = Approved(13, Image(), 1);
        HouseCandidate.Of(campaign, [draft, rejected, approved], 0).Creatives.Select(c => c.Id).ShouldBe([13]);
        Decide(Ctx(), InArticle, HouseCandidate.Of(campaign, [draft, rejected], 0)).Outcome.ShouldBe("bid");
    }

    [Fact]
    public void A_reply_carries_the_creative_as_plain_data()
    {
        var decision = Decide(Ctx(), InArticle, Candidate(1, SponsorData()));
        decision.Creative!.ClickUrl.ShouldBe("https://example.com/go");
        decision.Creative.Alt.ShouldBe("Dates");
        decision.Creative.Kind.ShouldBe("image");
    }

    [Theory]
    [InlineData("in-article", "in-article")]
    [InlineData("in-article-2", "in-article")]
    [InlineData("top-banner", "top-banner")]
    [InlineData("ad-slot-3", "other")]
    [InlineData("nonsense-1", "other")]
    [InlineData("", "other")]
    [InlineData(null, "other")]
    public void An_event_names_a_slot_type_or_other_so_a_page_cannot_make_up_counter_rows(string? slot, string expected) =>
        HouseEvents.SlotTypeOf(Settings, slot).ShouldBe(expected);

    [Fact]
    public void The_page_config_offers_the_house_call_only_when_asked_to()
    {
        var (without, _) = PageConfigBuilder.Build(Settings, "p1", "sports", "ar", false);
        without!.House.ShouldBeNull();
        var (with, _) = PageConfigBuilder.Build(Settings, "p1", "sports", "ar", false, house: true);
        with!.House.ShouldBe(new HouseConfig("/_ads/house", "/_ads/house-events"));
    }

    // The house bid (G3c): a CPM campaign competes in the auction wherever it is not already the answer.

    private static HouseBid? BidFor(HouseContext ctx, HouseSlot slot, params HouseCandidate[] candidates) => HouseDecider.BidFor(ctx, slot, candidates);

    [Fact]
    public void A_cpm_campaign_bids_when_an_auction_may_run_outside_the_house_countries()
    {
        var cpm = Candidate(1, CpmData(tier: "sa", amount: 30, currency: "SAR"));
        var bid = BidFor(Ctx(country: "SA"), InArticle, cpm);
        bid.ShouldNotBeNull();
        (bid.CampaignId, bid.CpmUsd, bid.Creative.Id).ShouldBe((1, 8m, 10));
        Decide(Ctx(country: "SA"), InArticle, cpm).Outcome.ShouldBe("bid"); // the outcome stays "bid": the page runs the auction
    }

    [Fact]
    public void There_is_no_bid_when_the_house_already_wins_or_no_auction_may_run()
    {
        var eg = Candidate(1, CpmData());
        BidFor(Ctx(country: "EG"), InArticle, eg).ShouldBeNull(); // a house country: outcome is "house"
        BidFor(Ctx(country: "SA", auction: false), InArticle, Candidate(2, CpmData(tier: "sa", amount: 30, currency: "SAR"))).ShouldBeNull();
        BidFor(Ctx(country: null), InArticle, eg).ShouldBeNull(); // no price in the default tier
    }

    [Fact]
    public void A_bid_follows_the_same_eligibility_as_the_house_outcome()
    {
        var sa = CpmData(tier: "sa", amount: 30, currency: "SAR");
        BidFor(Ctx(country: "SA"), InArticle, Candidate(1, sa)).ShouldNotBeNull();
        BidFor(Ctx(country: "SA", postOff: true), InArticle, Candidate(1, sa)).ShouldBeNull();
        BidFor(Ctx(country: "SA", settings: Settings with { Enabled = false }), InArticle, Candidate(1, sa)).ShouldBeNull();
        BidFor(Ctx(country: "SA", settings: WithDeal(Direct(slots: ["in-article"]))), InArticle, Candidate(1, sa)).ShouldBeNull();
        BidFor(Ctx(country: "SA"), InArticle, Candidate(1, sa with { Status = "paused" })).ShouldBeNull();
        BidFor(Ctx(country: "SA"), InArticle, Candidate(1, sa with { From = "2027-03-04" })).ShouldBeNull(); // not started
        BidFor(Ctx(country: "SA"), InArticle, Candidate(1, sa with { To = "2027-03-02" })).ShouldBeNull(); // ended
        BidFor(Ctx(country: "SA", lang: "en"), InArticle, Candidate(1, sa with { Targeting = new CampaignTargeting { Languages = ["ar"] } })).ShouldBeNull();
        BidFor(Ctx(country: "SA", device: "desktop"), InArticle, Candidate(1, sa with { Targeting = new CampaignTargeting { Devices = ["mobile"] } })).ShouldBeNull();
        BidFor(Ctx(country: "SA", section: "politics"), InArticle, Candidate(1, sa with { Targeting = new CampaignTargeting { Sections = ["sports"] } })).ShouldBeNull();
        BidFor(Ctx(country: "SA"), Top, Candidate(1, sa with { Targeting = new CampaignTargeting { SlotTypes = ["in-article"] } })).ShouldBeNull();
        BidFor(Ctx(country: "SA"), new HouseSlot("x", "unknown-type"), Candidate(1, sa)).ShouldBeNull();
        // Goal met, or the day's even-pacing share met: no bid.
        BidFor(Ctx(country: "SA"), InArticle, Candidate(1, sa, shown: 1000)).ShouldBeNull();
        BidFor(Ctx(country: "SA"), InArticle, Candidate(1, sa with { EvenPacing = true }, shown: 300)).ShouldBeNull();
        BidFor(Ctx(country: "SA"), InArticle, Candidate(1, sa with { EvenPacing = true }, shown: 299)).ShouldNotBeNull();
    }

    [Fact]
    public void A_sponsorship_that_fills_the_slot_leaves_no_bid_and_one_that_cannot_does_not_block_it()
    {
        var sa = Candidate(1, CpmData(tier: "sa", amount: 30, currency: "SAR"));
        BidFor(Ctx(country: "SA"), InArticle, sa, Candidate(2, SponsorData())).ShouldBeNull();
        // A sponsorship for another slot type does not take this slot.
        BidFor(Ctx(country: "SA"), InArticle, sa, Candidate(2, SponsorData(new CampaignTargeting { SlotTypes = ["top-banner"] }))).ShouldNotBeNull();
    }

    [Fact]
    public void The_dearest_campaign_bids_then_the_one_furthest_behind_and_a_native_creative_needs_a_slot_that_takes_it()
    {
        BidFor(Ctx(country: "SA"), InArticle,
            Candidate(1, CpmData(tier: "sa", amount: 20, currency: "SAR")), Candidate(2, CpmData(tier: "sa", amount: 30, currency: "SAR")))!.CampaignId.ShouldBe(2);
        BidFor(Ctx(country: "SA"), InArticle,
            Candidate(1, CpmData(tier: "sa", amount: 30, currency: "SAR"), shown: 250), Candidate(2, CpmData(tier: "sa", amount: 30, currency: "SAR"), shown: 50))!.CampaignId.ShouldBe(2);
        var native = Candidate(1, CpmData(tier: "sa", amount: 30, currency: "SAR"), 0, Approved(10, Native()));
        BidFor(Ctx(country: "SA"), InArticle, native).ShouldNotBeNull();
        BidFor(Ctx(country: "SA"), Top, native).ShouldBeNull();
        // The first campaign has no creative that fits the slot: the next one bids.
        var wrongSize = Candidate(1, CpmData(tier: "sa", amount: 40, currency: "SAR"), 0, Approved(10, Image(728, 90)));
        BidFor(Ctx(country: "SA"), InArticle, wrongSize, Candidate(2, CpmData(tier: "sa", amount: 30, currency: "SAR")))!.CampaignId.ShouldBe(2);
    }

    [Theory]
    [InlineData("SAR", 20, 5.3333)] // 20 / 3.75 = 5.33333...: cut, never rounded up
    [InlineData("SAR", 30, 8)]
    [InlineData("USD", 2.5, 2.5)]
    [InlineData("EGP", 100, 2)]
    public void A_bids_price_is_the_tiers_price_in_dollars_with_four_decimals_at_most(string currency, double amount, double expected)
    {
        var tier = currency == "SAR" ? "sa" : currency == "EGP" ? "eg" : "us";
        var country = currency == "SAR" ? "SA" : currency == "EGP" ? "EG" : "US";
        // EG is a house country; ask without it so the campaign bids.
        var settings = Settings with { HouseAlwaysWinsCountries = [] };
        var bid = BidFor(Ctx(country: country, settings: settings), InArticle, Candidate(1, CpmData(tier: tier, amount: (decimal)amount, currency: currency)));
        bid!.CpmUsd.ShouldBe((decimal)expected);
    }

    [Fact]
    public void A_price_that_cuts_to_nothing_does_not_bid()
    {
        var settings = Settings with { HouseAlwaysWinsCountries = [] };
        BidFor(Ctx(country: "EG", settings: settings), InArticle, Candidate(1, CpmData(amount: 0.001m))).ShouldBeNull(); // 0.00002 USD
    }
}
