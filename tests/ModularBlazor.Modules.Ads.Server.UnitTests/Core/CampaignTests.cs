using ModularBlazor.Modules.Ads.Server.Core.Campaigns;
using ModularBlazor.Modules.Ads.Server.Core.Settings;
using Shouldly;
using soft.square.net.WebApi.SharedKernel;
using Xunit;

namespace ModularBlazor.Modules.Ads.Server.UnitTests.Core;

public class CampaignTests
{
    private static readonly AdsSettings Settings = AdsSettings.Starter();
    private static readonly DateTimeOffset Now = TestClock.Start;

    private static CampaignData Cpm(params (string Tier, decimal Amount, string Currency)[] prices) => new()
    {
        AdvertiserId = 1, Name = "Ramadan", From = "2027-02-01", To = "2027-02-28",
        Prices = [.. prices.Select(p => new TierPrice { Tier = p.Tier, Amount = p.Amount, Currency = p.Currency })]
    };

    private static CampaignData Sponsorship(string from = "2027-03-01", string to = "2027-03-07", string[]? slots = null, string[]? sections = null) => new()
    {
        AdvertiserId = 1, Name = "Sponsor", Pricing = "sponsorship", From = from, To = to, FlatPrice = 5000m, FlatCurrency = "SAR",
        Targeting = new CampaignTargeting { SlotTypes = slots ?? [], Sections = sections ?? [] }
    };

    private static CreativeData Image() => new()
    {
        Width = 300, Height = 250, Alt = "Dates", ImageUrl = "https://cdn.example.com/a.gif", ClickUrl = "https://example.com/offer"
    };

    private static IReadOnlyList<string> Problems(CampaignData data) => data.Normalized().Validate(Settings);

    [Theory]
    [InlineData("https://example.com/a?b=1#c", true)]
    [InlineData("HTTPS://example.com", true)]
    [InlineData("http://example.com", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("data:text/html,x", false)]
    [InlineData("//example.com/x", false)]
    [InlineData("/relative", false)]
    [InlineData("https://user:pw@example.com", false)]
    [InlineData("https://exa mple.com", false)]
    [InlineData("https://example.com\\@evil.example", false)]
    [InlineData("https://", false)]
    [InlineData(null, false)]
    public void A_click_address_is_https(string? address, bool allowed) => AdAddresses.IsHttps(address).ShouldBe(allowed);

    [Theory]
    [InlineData("/api/storage/public/acme/0190-ab/photo%20one.png", true)]
    [InlineData("https://cdn.example.com/a.png", true)]
    [InlineData("http://cdn.example.com/a.png", false)]
    [InlineData("/api/storage/public/acme/0190", false)]
    [InlineData("/api/storage/public/acme/0190/a.png?x=1", false)]
    [InlineData("/api/storage/public/acme/../a.png", false)]
    [InlineData("/api/storage/public/acme/%2e%2e/a.png", false)]
    [InlineData("/api/storage/public/acme/1/a%2F..%2Fb", false)]
    [InlineData("/api/storage/files/acme/1/a.png", false)]
    [InlineData("/logo.png", false)]
    public void A_picture_is_https_or_in_public_storage(string address, bool allowed) => AdAddresses.IsImage(address).ShouldBe(allowed);

    [Fact]
    public void A_cpm_price_is_per_tier_in_the_tiers_currency()
    {
        Problems(Cpm(("sa", 12.5m, "SAR"), ("kw", 1.125m, "KWD"), ("us", 4m, "USD"))).ShouldBeEmpty();
        Problems(Cpm(("sa", 12m, "USD"))).ShouldHaveSingleItem().ShouldContain("priced in SAR");
        Problems(Cpm()).ShouldContain(p => p.Contains("at least one country tier"));
        Problems(Cpm(("sa", 0m, "SAR"))).ShouldHaveSingleItem().ShouldContain("above 0");
        Problems(Cpm(("sa", 1.2345m, "SAR"))).ShouldHaveSingleItem().ShouldContain("three decimals");
        Problems(Cpm(("sa", 1m, "SAR"), ("sa", 2m, "SAR"))).ShouldContain(p => p.Contains("more than one price"));
        Problems(Cpm(("mars", 1m, "USD"))).ShouldHaveSingleItem().ShouldContain("unknown country tier");
        Problems(Cpm(("us", 4m, "USD")) with { FlatPrice = 1 }).ShouldHaveSingleItem().ShouldContain("not a flat price");
    }

    [Fact]
    public void A_tier_currency_needs_an_exchange_rate()
    {
        var noRates = Settings with { Prebid = Settings.Prebid with { Rates = [] } };
        Cpm(("sa", 12m, "SAR")).Validate(noRates).ShouldHaveSingleItem().ShouldContain("exchange rate for SAR");
    }

    [Fact]
    public void Settings_saved_without_a_tier_currency_read_as_dollars()
    {
        var read = AdsSettingsJson.Read("""{ "tiers": [ { "code": "row", "name": "Rest", "countries": [] } ] }""");
        read.Tiers.Single().Currency.ShouldBe("USD");
        AdsSettings.Starter().Tiers.Single(t => t.Code == "eg").Currency.ShouldBe("EGP");
        (AdsSettings.Starter() with { Tiers = [new CountryTier { Code = "row", Name = "Rest", Currency = "riyal" }] })
            .Validate().ShouldContain(p => p.Contains("three upper-case letters"));
    }

    [Fact]
    public void A_sponsorship_has_one_flat_price_and_no_goal()
    {
        Problems(Sponsorship()).ShouldBeEmpty();
        Problems(Sponsorship() with { FlatPrice = null }).ShouldHaveSingleItem().ShouldContain("flat price above 0");
        Problems(Sponsorship() with { FlatCurrency = "XYZ" }).ShouldHaveSingleItem().ShouldContain("currency");
        Problems(Sponsorship() with { Prices = [new TierPrice { Tier = "us", Amount = 1, Currency = "USD" }] }).ShouldNotBeEmpty();
        Problems(Sponsorship() with { ImpressionGoal = 10 }).ShouldHaveSingleItem().ShouldContain("no impression goal");
        Problems(Sponsorship() with { Pricing = "cpc" }).ShouldHaveSingleItem().ShouldContain("cpm");
    }

    [Fact]
    public void Dates_goal_and_targeting_are_checked()
    {
        var good = Cpm(("us", 4m, "USD"));
        Problems(good with { From = "01/02/2027" }).ShouldHaveSingleItem().ShouldContain("first day");
        Problems(good with { To = "2027-01-31" }).ShouldHaveSingleItem().ShouldContain("not before");
        Problems(good with { To = good.From }).ShouldBeEmpty();
        Problems(good with { EvenPacing = true }).ShouldHaveSingleItem().ShouldContain("needs an impression goal");
        Problems(good with { ImpressionGoal = 0 }).ShouldHaveSingleItem().ShouldContain("impression goal");
        Problems(good with { ImpressionGoal = 1000, EvenPacing = true }).ShouldBeEmpty();
        Problems(good with { Targeting = new CampaignTargeting { SlotTypes = ["sky"], Devices = ["tv"], Languages = ["arabic"], Sections = ["a b"] } })
            .Count.ShouldBe(4);
        Problems(good with { Targeting = new CampaignTargeting { Tiers = ["us", "sa"] } }).ShouldHaveSingleItem().ShouldContain("no price");
        Problems(good with { Targeting = new CampaignTargeting { Tiers = ["sa"] } }).Count.ShouldBe(2);
    }

    [Fact]
    public void Targeting_is_stored_trimmed_and_read_back()
    {
        var data = Cpm(("us", 4m, "USD")) with
        {
            Name = " Ramadan ",
            Targeting = new CampaignTargeting { SlotTypes = ["rail", "rail"], Sections = ["12", "*"], Languages = ["AR", "ar"] }
        };
        var read = Campaign.Create(data, Settings, "u1", Now).Data();
        read.Name.ShouldBe("Ramadan");
        read.Targeting.SlotTypes.ShouldBe(["rail"]);
        read.Targeting.Sections.ShouldBeEmpty(); // "*" is every section
        read.Targeting.Languages.ShouldBe(["ar"]);
        (read.From, read.To).ShouldBe(("2027-02-01", "2027-02-28"));
        read.Prices.Single().Amount.ShouldBe(4m);
    }

    [Theory]
    [InlineData("2027-03-07", "2027-03-09", new string[0], new string[0], true)] // the last day is shared
    [InlineData("2027-03-08", "2027-03-09", new string[0], new string[0], false)]
    [InlineData("2027-02-20", "2027-03-01", new[] { "rail" }, new[] { "12" }, true)]
    [InlineData("2027-03-02", "2027-03-03", new[] { "top-banner" }, new[] { "12" }, false)] // another slot
    [InlineData("2027-03-02", "2027-03-03", new[] { "rail" }, new[] { "13" }, false)] // another section
    [InlineData("2027-03-02", "2027-03-03", new[] { "rail" }, new string[0], true)] // any section covers 12
    [InlineData("2027-03-02", "2027-03-03", new string[0], new[] { "12", "13" }, true)] // any slot covers the rail
    public void Sponsorships_clash_on_a_shared_day_slot_type_and_section(string from, string to, string[] slots, string[] sections, bool clash)
    {
        var booked = Booking.Of(Sponsorship(slots: ["rail"], sections: ["12"]));
        Booking.Of(Sponsorship(from, to, slots, sections)).Clashes(booked).ShouldBe(clash);
        booked.Clashes(Booking.Of(Sponsorship(from, to, slots, sections))).ShouldBe(clash);
    }

    [Fact]
    public void A_creative_is_an_image_of_one_size_or_native()
    {
        Image().Normalized().Validate().ShouldBeEmpty();
        (Image() with { Alt = " " }).Normalized().Validate().ShouldHaveSingleItem().ShouldContain("alternative text");
        (Image() with { Width = null }).Validate().ShouldHaveSingleItem().ShouldContain("width and height");
        (Image() with { Kind = "html" }).Validate().ShouldContain(p => p.Contains("image or native"));
        (Image() with { ClickUrl = "http://example.com" }).Validate().ShouldHaveSingleItem().ShouldContain("click address");

        var native = new CreativeData
        {
            Kind = "native", Title = "Dates from Madinah", SponsorName = "Tamr Co",
            ImageUrl = "/api/storage/public/acme/1/dates.png", ClickUrl = "https://example.com"
        };
        native.Validate().ShouldBeEmpty();
        (native with { SponsorName = null }).Validate().ShouldHaveSingleItem().ShouldContain("sponsor");
        (native with { Width = 300 }).Validate().ShouldHaveSingleItem().ShouldContain("no size");
    }

    [Fact]
    public void Only_an_approval_makes_a_creative_approved_and_any_change_returns_it_to_draft()
    {
        var creative = Creative.Create(1, Image(), "editor", Now);
        (creative.Status, creative.Version).ShouldBe(("draft", 1));

        creative.Approve("approver", Now.AddHours(1));
        (creative.Status, creative.ReviewedBy, creative.Version).ShouldBe(("approved", "approver", 2));

        creative.Change(Image() with { Alt = " Dates " }, "editor", Now.AddHours(2)).ShouldBeFalse(); // the same after trimming
        creative.Status.ShouldBe("approved");

        creative.Change(Image() with { ClickUrl = "https://elsewhere.example" }, "editor", Now.AddHours(3)).ShouldBeTrue();
        (creative.Status, creative.ReviewedBy, creative.ReviewedAt, creative.Version).ShouldBe(("draft", null, null, 3));

        creative.Reject(" wrong link ", "approver", Now.AddHours(4));
        (creative.Status, creative.RejectReason).ShouldBe(("rejected", "wrong link"));
        creative.Change(Image(), "editor", Now.AddHours(5));
        (creative.Status, creative.RejectReason).ShouldBe(("draft", null));

        Should.Throw<DomainException>(() => creative.Change(Image() with { ImageUrl = "http://x.example/a.png" }, "editor", Now));
        Should.Throw<DomainException>(() => creative.Reject(new string('x', 301), "approver", Now));
    }

    [Fact]
    public void An_advertiser_needs_a_name_and_a_plausible_contact()
    {
        new AdvertiserData { Name = "Tamr Co", ContactEmail = "a@b.example" }.Validate().ShouldBeEmpty();
        new AdvertiserData { Name = "", ContactEmail = "nobody", Status = "gone" }.Validate().Count.ShouldBe(3);
    }
}
