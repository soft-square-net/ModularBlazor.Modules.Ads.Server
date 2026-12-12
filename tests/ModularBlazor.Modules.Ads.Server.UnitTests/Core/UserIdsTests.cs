using ModularBlazor.Modules.Ads.Server.Core.Pages;
using ModularBlazor.Modules.Ads.Server.Core.Settings;
using Shouldly;
using Xunit;

namespace ModularBlazor.Modules.Ads.Server.UnitTests.Core;

public class UserIdsTests
{
    private static AdsSettings Settings(params UserIdProvider[] ids) => AdsSettings.Starter() with
    {
        Enabled = true,
        GamNetworkCode = "1234567",
        AdSensePublisherId = "ca-pub-1234567890123456",
        Prebid = new PrebidSettings { Enabled = true, PbsUrl = "https://p.example.com", Bidders = [new Bidder { Code = "rubicon" }], UserIds = ids }
    };

    private static UserIdProvider Id5(string? partner = "173") => new()
    {
        Name = UserIdNames.Id5, Enabled = true,
        Params = partner is null ? new Dictionary<string, string>() : new Dictionary<string, string> { ["partner"] = partner }
    };

    [Fact]
    public void Off_by_default_so_the_page_carries_no_user_ids()
    {
        PageConfigBuilder.Build(Settings(), "p1", "news", "ar", false).Config!.Prebid!.UserIds.ShouldBeNull();
    }

    [Fact]
    public void Only_enabled_providers_reach_the_page()
    {
        var settings = Settings(new UserIdProvider { Name = UserIdNames.SharedId, Enabled = true }, Id5() with { Enabled = false });
        var ids = PageConfigBuilder.Build(settings, "p1", "news", "ar", false).Config!.Prebid!.UserIds!;
        ids.Select(i => i.Name).ShouldBe(["sharedid"]);
    }

    [Fact]
    public void Id5_needs_its_partner_number_and_uid2_its_keys_when_enabled()
    {
        Settings(Id5()).Validate().ShouldBeEmpty();
        Settings(Id5(partner: null)).Validate().ShouldContain(e => e.Contains("partner"));
        Settings(new UserIdProvider { Name = UserIdNames.Uid2, Enabled = true }).Validate().Count(e => e.Contains("uid2")).ShouldBe(2);
        Settings(Id5(partner: null) with { Enabled = false }).Validate().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("<script>")]
    [InlineData("a b")]
    public void Parameter_values_are_restricted(string value) => Settings(Id5(value)).Validate().ShouldNotBeEmpty();

    [Fact]
    public void Unknown_providers_parameters_and_duplicates_are_refused()
    {
        Settings(new UserIdProvider { Name = "liveramp", Enabled = true }).Validate().ShouldNotBeEmpty();
        Settings(Id5() with { Params = new Dictionary<string, string> { ["partner"] = "1", ["x"] = "2" } }).Validate().ShouldNotBeEmpty();
        Settings(Id5(), Id5()).Validate().ShouldContain(e => e.Contains("more than once"));
    }
}
