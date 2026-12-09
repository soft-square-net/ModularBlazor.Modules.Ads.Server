using System.Text.Json;
using System.Text.Json.Nodes;
using ModularBlazor.Modules.Ads.Server.Admin.Pages;

namespace ModularBlazor.Modules.Ads.Server.Admin.Tests;

/// <summary>The admin pages against a fake API (bUnit): they load the settings, save the whole document based on the
/// version they read, and show every text in the user's language.</summary>
public sealed class AdminPagesTests : AdsTestContext
{
    private IRenderedComponent<T> Loaded<T>(string selector) where T : Microsoft.AspNetCore.Components.IComponent
    {
        var cut = Render<T>();
        cut.WaitForAssertion(() => cut.FindAll(selector).ShouldNotBeEmpty());
        return cut;
    }

    [Fact]
    public void The_settings_page_saves_the_document_based_on_the_version_it_read()
    {
        var cut = Loaded<General>("#ad-network");
        cut.Find("#ad-network").GetAttribute("value").ShouldBe("1234567");
        cut.Find("#ad-house").Change("eg, sa");
        cut.Find("#ad-comment").Change("Saudi too");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Api.Calls.ShouldContain(("PUT", "/api/ads/settings")));
        var save = JsonNode.Parse(Api.Bodies.Last())!;
        save["basedOn"]!.GetValue<int>().ShouldBe(3);
        save["comment"]!.GetValue<string>().ShouldBe("Saudi too");
        save["settings"]!["houseAlwaysWinsCountries"]!.AsArray().Select(c => c!.GetValue<string>()).ShouldBe(["EG", "SA"]);
        save["settings"]!["floors"]![0]!["tier"]!.GetValue<string>().ShouldBe("eg"); // the parts this page does not edit are kept
        cut.WaitForAssertion(() => cut.Markup.ShouldContain("Version 4"));
    }

    [Fact]
    public void The_slots_page_reads_and_writes_sizes_as_one_line()
    {
        var cut = Loaded<Slots>(".ad-table tbody tr");
        var sizes = cut.FindAll(".ad-table tbody input")[2];
        sizes.GetAttribute("value").ShouldBe("0: 320x50 | 768: 728x90");
        sizes.Change("0: 320x50 320x100 | 768: 728x90 970x250");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Api.Calls.ShouldContain(("PUT", "/api/ads/settings")));
        var slot = JsonNode.Parse(Api.Bodies.Last())!["settings"]!["slots"]![0]!;
        slot["sizes"]![1]!["sizes"]!.AsArray().Select(s => $"{s!["width"]}x{s["height"]}").ShouldBe(["728x90", "970x250"]);
    }

    [Fact]
    public void Bad_sizes_are_explained_and_not_saved()
    {
        var cut = Loaded<Slots>(".ad-table tbody tr");
        cut.FindAll(".ad-table tbody input")[2].Change("wide");
        cut.Find("form").Submit();

        cut.Find(".ad-error").TextContent.ShouldContain("sizes look like");
        Api.Calls.ShouldNotContain(("PUT", "/api/ads/settings"));
    }

    [Fact]
    public void The_pricing_page_keeps_floors_in_dollars_with_two_decimals()
    {
        var cut = Loaded<Pricing>(".ad-num");
        cut.Find(".ad-num").Change("0.125");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Api.Calls.ShouldContain(("PUT", "/api/ads/settings")));
        JsonNode.Parse(Api.Bodies.Last())!["settings"]!["floors"]![0]!["cpmUsd"]!.GetValue<double>().ShouldBe(0.12);
    }

    [Fact]
    public void The_gam_page_says_when_the_host_has_no_key()
    {
        Api.KeyConfigured = false;
        var cut = Loaded<Gam>(".ad-warning");
        cut.Find(".ad-warning").TextContent.ShouldContain("Modules:Settings:ads:Ads:Gam:ServiceAccountJson");
        cut.FindAll("button").Where(b => b.TextContent is "Dry run" or "Sync to GAM").ShouldAllBe(b => b.HasAttribute("disabled"));
    }

    [Fact]
    public void A_dry_run_lists_the_changes()
    {
        var cut = Loaded<Gam>(".ad-ok");
        cut.FindAll("button").Single(b => b.TextContent == "Dry run").Click();
        cut.WaitForAssertion(() => cut.Markup.ShouldContain("ads-server: eg any"));
        Api.Calls.ShouldContain(("POST", "/api/ads/gam/sync?dryRun=true"));
    }

    [Fact]
    public void In_arabic_the_posts_page_is_arabic_and_typed_text_follows_its_own_direction() => InCulture("ar", () =>
    {
        var cut = Loaded<Posts>(".ad-table tbody tr");
        cut.Find("label[for=ad-post]").TextContent.ShouldBe("المعرّف العام للمنشور");
        cut.FindAll(".ad-tab").Select(t => t.TextContent).ShouldContain("منشورات بلا إعلانات");
        cut.Find("#ad-reason").GetAttribute("dir").ShouldBe("auto");
    });

    [Fact]
    public void Every_text_the_pages_use_has_an_arabic_translation()
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../src/ModularBlazor.Modules.Ads.Server.Admin"));
        var arabic = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "i18n/ar.json")))!.AsObject().Select(p => p.Key).ToHashSet();
        var used = Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".razor") || f.EndsWith(".cs")) && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .SelectMany(f => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f), "L\\[\"([^\"]*)\"").Select(m => m.Groups[1].Value))
            .Distinct();
        used.Where(k => !arabic.Contains(k)).ShouldBeEmpty();
    }
}
