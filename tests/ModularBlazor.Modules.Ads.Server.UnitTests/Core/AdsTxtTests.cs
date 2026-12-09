using ModularBlazor.Modules.Ads.Server.Core.Settings;
using Shouldly;
using Xunit;

namespace ModularBlazor.Modules.Ads.Server.UnitTests.Core;

public class AdsTxtTests
{
    [Fact]
    public void The_google_line_comes_from_the_publisher_id_then_the_admins_lines_without_duplicates()
    {
        var settings = AdsSettings.Starter() with
        {
            AdSensePublisherId = "ca-pub-1234567890123456",
            AdsTxtLines = ["google.com,pub-1234567890123456,DIRECT,f08c47fec0942fa0", "amazon-adsystem.com, 1234, DIRECT", "OWNERDOMAIN=example.com"]
        };
        AdsTxt.Build(settings).ShouldBe(
            "google.com, pub-1234567890123456, DIRECT, f08c47fec0942fa0\namazon-adsystem.com, 1234, DIRECT\nOWNERDOMAIN=example.com\n");
    }

    [Theory]
    [InlineData("appnexus.com, 1234, RESELLER, f5ab79cb980f11d1", true)]
    [InlineData("# a comment", true)]
    [InlineData("CONTACT=ads@example.com", true)]
    [InlineData("not a line", false)]
    [InlineData("example.com, 1, MAYBE", false)]
    [InlineData("a.com, 1, DIRECT\nb.com, 2, DIRECT", false)]
    public void Lines_are_checked(string line, bool valid) => AdsTxt.IsValidLine(line).ShouldBe(valid);
}
