using ModularBlazor.Modules.Ads.Server.Core.Pages;
using ModularBlazor.Modules.Ads.Server.Core.Settings;
using Shouldly;
using Xunit;

namespace ModularBlazor.Modules.Ads.Server.UnitTests.Core;

public class PrebidSettingsTests
{
    private static AdsSettings On(Func<PrebidSettings, PrebidSettings>? change = null)
    {
        var prebid = new PrebidSettings
        {
            Enabled = true, PbsUrl = "https://pbs.example.com",
            Bidders = [new Bidder { Code = "rubicon", Params = new Dictionary<string, string> { ["*"] = """{"accountId":1}""" } }]
        };
        return AdsSettings.Starter() with { Prebid = change?.Invoke(prebid) ?? prebid };
    }

    [Fact]
    public void Header_bidding_is_off_by_default_and_the_starter_is_still_valid()
    {
        AdsSettings.Starter().Prebid.Enabled.ShouldBeFalse();
        AdsSettings.Starter().Validate().ShouldBeEmpty();
        On().Validate().ShouldBeEmpty();
    }

    [Fact]
    public void A_document_saved_before_G2_reads_as_off()
    {
        var json = AdsSettingsJson.Write(AdsSettings.Starter());
        var old = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
        old.Remove("prebid");
        AdsSettingsJson.Read(old.ToJsonString()).Prebid.Enabled.ShouldBeFalse();
    }

    [Fact]
    public void Timeouts_must_be_ordered_so_the_server_answers_in_time()
    {
        On(p => p with { PbsTimeoutMs = 800 }).Validate().ShouldContain(p => p.Contains("below the bidder timeout"));
        On(p => p with { TimeoutMs = 3000 }).Validate().ShouldContain(p => p.Contains("below the failsafe"));
    }

    [Fact]
    public void The_page_config_carries_Prebid_Servers_timeout()
    {
        var site = On(p => p with { TimeoutMs = 900, PbsTimeoutMs = 400 }) with
        {
            Enabled = true, GamNetworkCode = "1234567", AdSensePublisherId = "ca-pub-1234567890123456"
        };
        var config = PageConfigBuilder.Build(site, "p1", "sports", "ar", postOff: false).Config!;
        config.Prebid!.PbsTimeoutMs.ShouldBe(400);
        config.Prebid.TimeoutMs.ShouldBe(900);
    }

    [Fact]
    public void On_needs_an_enabled_bidder_and_for_server_bidders_the_servers_address()
    {
        On(p => p with { Bidders = [] }).Validate().ShouldContain(p => p.Contains("at least one enabled bidder"));
        On(p => p with { PbsUrl = null }).Validate().ShouldContain(p => p.Contains("Prebid Server's address"));
        On(p => p with { PbsUrl = null, Bidders = [new Bidder { Code = "criteo", Mode = BidderModes.Browser }] }).Validate().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("""{"a":1}""", true)]
    [InlineData("[1]", false)]
    [InlineData("not json", false)]
    public void Bidder_parameters_are_a_json_object(string json, bool valid)
    {
        var settings = On(p => p with { Bidders = [new Bidder { Code = "rubicon", Params = new Dictionary<string, string> { ["top-banner"] = json } }] });
        settings.Validate().Any(e => e.Contains("JSON object")).ShouldBe(!valid);
    }

    [Fact]
    public void Parameters_for_an_unknown_slot_type_and_duplicate_bidders_are_refused()
    {
        On(p => p with { Bidders = [new Bidder { Code = "rubicon", Params = new Dictionary<string, string> { ["nope"] = "{}" } }] })
            .Validate().ShouldContain(p => p.Contains("unknown slot type 'nope'"));
        On(p => p with { Bidders = [.. p.Bidders, .. p.Bidders] }).Validate().ShouldContain(p => p.Contains("appears more than once"));
    }

    [Fact]
    public void Price_buckets_rise_and_their_steps_fit()
    {
        On(p => p with { Buckets = [new(8m, 0.05m), new(3m, 0.01m)] }).Validate().ShouldContain(p => p.Contains("rise"));
        On(p => p with { Buckets = [new(3m, 0.07m)] }).Validate().ShouldContain(p => p.Contains("must fit"));
        On(p => p with { Buckets = [] }).Validate().ShouldContain(p => p.Contains("price buckets"));
    }

    [Theory]
    [InlineData(0.004, 0.01)]
    [InlineData(2.5, 0.01)]
    [InlineData(5, 0.05)]
    [InlineData(50, 0.5)]
    public void A_cpm_takes_the_step_of_its_bucket(double cpm, double step) =>
        new PrebidSettings().StepFor((decimal)cpm).ShouldBe((decimal)step);

    [Fact]
    public void The_page_config_carries_header_bidding_only_when_on_and_only_enabled_bidders()
    {
        var site = On(p => p with { Bidders = [.. p.Bidders, new Bidder { Code = "ix", Enabled = false }] }) with
        {
            Enabled = true, GamNetworkCode = "1234567", AdSensePublisherId = "ca-pub-1234567890123456"
        };
        var (config, _) = PageConfigBuilder.Build(site, "p1", "sports", "ar", postOff: false);
        var prebid = config!.Prebid.ShouldNotBeNull();
        prebid.Bidders.Select(b => b.Code).ShouldBe(["rubicon"]);
        prebid.Bidders[0].Params.Keys.ShouldBe(["top-banner", "in-article", "mobile-anchor"], ignoreOrder: true);
        prebid.PbsUrl.ShouldBe("https://pbs.example.com");
        prebid.Floors.Url.ShouldBe(PageConfigBuilder.FloorsPath);
        prebid.Analytics.Sample.ShouldBe(10);

        var off = PageConfigBuilder.Build(site with { Prebid = site.Prebid with { Enabled = false } }, "p1", "sports", "ar", false);
        off.Config!.Prebid.ShouldBeNull();
    }
}
