using System.Text.Json;
using ModularBlazor.Modules.Ads.Server.Web.Prebid;

namespace ModularBlazor.Modules.Ads.Server.UnitTests.Web;

public class AnalyticsBodyTests
{
    [Fact]
    public void What_the_browser_reports_reaches_the_counters_whole()
    {
        var body = JsonSerializer.Deserialize<PostAnalytics.ReportBody>(
            """{"sample":100,"events":[{"bidder":"sovrn","slotType":"top-banner","size":"728x90","outcome":"lost","cpm":2.5,"reason":"lost-google","dealId":"D-1"}]}""",
            JsonSerializerOptions.Web)!;

        var e = body.Events.Single().ToEvent();

        e.Reason.ShouldBe("lost-google");
        e.DealId.ShouldBe("D-1");
        e.Outcome.ShouldBe("lost");
        e.Cpm.ShouldBe(2.5m);
    }
}
