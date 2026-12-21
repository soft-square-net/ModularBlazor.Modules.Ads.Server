using System.Text.Json;
using System.Text.Json.Nodes;
using ModularBlazor.Modules.Ads.Server.Admin.Pages;
using ModularBlazor.Modules.Ads.Server.Admin.Shared;
using soft.square.net.ModularBlazor.Abstractions;

namespace ModularBlazor.Modules.Ads.Server.Admin.Tests;

/// <summary>The advertiser and campaign pages against the fake API (bUnit).</summary>
public sealed class CampaignPagesTests : AdsTestContext
{
    [Fact]
    public void An_advertiser_is_added()
    {
        var cut = Render<Advertisers>();
        cut.WaitForAssertion(() => cut.Markup.ShouldContain("Tamr Co"));
        cut.Find("#av-name").Change("Nile Books");
        cut.Find("#av-email").Change("sales@nile.example");
        cut.Find("form.ad-card").Submit();

        cut.WaitForAssertion(() => Api.Calls.ShouldContain(("POST", "/api/ads/advertisers")));
        var sent = JsonNode.Parse(Api.Bodies.Last())!;
        sent["name"]!.GetValue<string>().ShouldBe("Nile Books");
        sent["contactEmail"]!.GetValue<string>().ShouldBe("sales@nile.example");
    }

    [Fact]
    public void A_cpm_campaign_is_priced_only_in_the_tiers_given_a_price()
    {
        var cut = Render<CampaignEdit>(p => p.Add(c => c.Id, 7));
        cut.WaitForAssertion(() => cut.Find("#cp-name").GetAttribute("value").ShouldBe("Dates"));
        cut.Find("input[data-tier=sa]").Change("12.5");
        cut.Find("#cp-goal").Change("1000");
        cut.Find("#cp-pacing").Change(true);
        cut.Find("input[data-device=mobile]").Change(true);
        cut.Find("#cp-languages").Change("ar, en");
        cut.Find("#cp-form").Submit();

        cut.WaitForAssertion(() => Api.Calls.ShouldContain(("PUT", "/api/ads/campaigns/7")));
        var save = JsonNode.Parse(Api.Bodies.Last())!;
        save["basedOn"]!.GetValue<int>().ShouldBe(2);
        var campaign = save["campaign"]!;
        campaign["prices"]!.AsArray().Select(p => (p!["tier"]!.GetValue<string>(), p["currency"]!.GetValue<string>(), p["amount"]!.GetValue<double>()))
            .ShouldBe([("sa", "SAR", 12.5), ("eg", "EGP", 25)]);
        campaign["impressionGoal"]!.GetValue<long>().ShouldBe(1000);
        campaign["evenPacing"]!.GetValue<bool>().ShouldBeTrue();
        campaign["targeting"]!["devices"]!.AsArray().Single()!.GetValue<string>().ShouldBe("mobile");
        campaign["targeting"]!["languages"]!.AsArray().Count.ShouldBe(2);
    }

    [Fact]
    public void Approving_a_creative_sends_the_version_on_the_screen()
    {
        var cut = Render<CampaignEdit>(p => p.Add(c => c.Id, 7));
        cut.WaitForAssertion(() => cut.FindAll(".cr-approve").ShouldNotBeEmpty());
        cut.Find(".cr-approve").Click();
        cut.WaitForAssertion(() => Api.Calls.ShouldContain(("POST", "/api/ads/creatives/3/approve")));
        JsonNode.Parse(Api.Bodies.Last())!["basedOn"]!.GetValue<int>().ShouldBe(4);
    }

    [Theory]
    [InlineData("""{ "ids": ["f1"], "files": [ { "id": "f1", "publicUrl": "http://localhost:5000/api/storage/public/acme/f1/a.png" } ] }""", "/api/storage/public/acme/f1/a.png")]
    [InlineData("""{ "ids": ["f1"], "items": [ { "id": "f1", "url": "https://cdn.example.com/a.png" } ] }""", "https://cdn.example.com/a.png")]
    [InlineData("""{ "ids": ["f1"], "files": [ { "id": "f1", "publicUrl": null } ] }""", null)]
    public void A_picked_file_is_kept_by_its_public_address(string answer, string? address)
    {
        var picked = CreativesPanel.Picked(JsonDocument.Parse(answer).RootElement);
        picked.ShouldNotBeNull();
        picked.Value.Id.ShouldBe("f1");
        picked.Value.Address.ShouldBe(address);
    }

    [Fact]
    public void Storages_picker_is_offered_only_when_it_is_there_and_the_campaign_pages_speak_arabic()
    {
        var without = Render<CampaignEdit>(p => p.Add(c => c.Id, 7));
        without.WaitForAssertion(() => without.FindAll("#cr-image").ShouldNotBeEmpty());
        without.FindAll(".cr-pick").ShouldBeEmpty();

        Dialogs.IsAvailable("Module.Storage/pick-files").Returns(true);
        InCulture("ar", () =>
        {
            var cut = Render<CampaignEdit>(p => p.Add(c => c.Id, 7));
            cut.WaitForAssertion(() => cut.FindAll(".cr-pick").ShouldNotBeEmpty());
            cut.Markup.ShouldContain("اختيار من التخزين");
            cut.Markup.ShouldContain("المواد الإعلانية");
        });
    }

    [Fact]
    public void The_report_page_shows_the_table_the_totals_and_the_goal_for_the_default_days()
    {
        var cut = Render<CampaignReportPage>(p => p.Add(c => c.Id, 7));
        cut.WaitForAssertion(() => cut.FindAll("#rp-table tbody tr").Count.ShouldBe(2));
        var call = Api.Calls.Single(c => c.Path.StartsWith("/api/ads/campaigns/7/report", StringComparison.Ordinal)).Path;
        call.ShouldContain("from=");
        call.ShouldContain("to=");
        var first = cut.FindAll("#rp-table tbody tr")[0].QuerySelectorAll("td").Select(c => c.TextContent).ToArray();
        first.ShouldBe(["2027-03-02", "3", "3000", "25", "0.83%", "35", "15", "20"]);
        cut.Find(".rp-total").TextContent.ShouldContain("3100");
        cut.Find(".rp-total").TextContent.ShouldContain("20.8");
        var goal = cut.Find("#rp-goal").TextContent;
        goal.ShouldContain("250 / 1000");
        goal.ShouldContain("Behind");
    }

    [Fact]
    public void A_range_is_sent_and_the_csv_is_fetched_with_the_api_and_offered_as_a_download()
    {
        var cut = Render<CampaignReportPage>(p => p.Add(c => c.Id, 7));
        cut.WaitForAssertion(() => cut.FindAll("#rp-table tbody tr").ShouldNotBeEmpty());
        cut.Find("#rp-from").Change("2027-01-01");
        cut.Find("#rp-to").Change("2027-01-31");
        cut.Find("#rp-form").Submit();
        cut.WaitForAssertion(() => Api.Calls.ShouldContain(("GET", "/api/ads/campaigns/7/report?from=2027-01-01&to=2027-01-31")));

        cut.FindAll("#rp-csv-link").ShouldBeEmpty();
        cut.Find("#rp-csv").Click();
        cut.WaitForAssertion(() => cut.FindAll("#rp-csv-link").ShouldNotBeEmpty());
        Api.Calls.ShouldContain(("GET", "/api/ads/campaigns/7/report?from=2027-01-01&to=2027-01-31&format=csv"));
        var link = cut.Find("#rp-csv-link");
        link.GetAttribute("download").ShouldBe("campaign-7-report-2027-01-01-2027-01-31.csv");
        var href = link.GetAttribute("href")!;
        href.ShouldStartWith("data:text/csv;charset=utf-8;base64,");
        System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(href[(href.IndexOf("base64,", StringComparison.Ordinal) + 7)..])).ShouldContain("2027-03-03,3");
    }

    [Fact]
    public void The_campaign_page_links_to_its_report_and_the_report_speaks_arabic()
    {
        var edit = Render<CampaignEdit>(p => p.Add(c => c.Id, 7));
        edit.WaitForAssertion(() => edit.Find("#cp-report").GetAttribute("href").ShouldBe("ads/campaigns/7/report"));
        InCulture("ar", () =>
        {
            var cut = Render<CampaignReportPage>(p => p.Add(c => c.Id, 7));
            cut.WaitForAssertion(() => cut.FindAll("#rp-table tbody tr").ShouldNotBeEmpty());
            cut.Markup.ShouldContain("المشاهدات");
            cut.Markup.ShouldContain("نسبة النقر");
            cut.Markup.ShouldContain("الإجمالي");
            cut.Markup.ShouldContain("متأخرة");
        });
    }
}
