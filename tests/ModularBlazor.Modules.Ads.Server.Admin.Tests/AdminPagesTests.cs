using System.Text.Json;
using System.Text.Json.Nodes;
using ModularBlazor.Modules.Ads.Server.Admin.Pages;
using soft.square.net.ModularBlazor.Abstractions.Lookups;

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
    public void The_header_bidding_page_edits_buckets_and_rates_as_lines_and_keeps_the_rest()
    {
        var cut = Loaded<Prebid>("#pb-buckets");
        cut.Find("#pb-buckets").Change("3 0.01\n8 0.05\n20 0.5");
        cut.Find("#pb-timeout").Change("900");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Api.Calls.ShouldContain(("PUT", "/api/ads/settings")));
        var prebid = JsonNode.Parse(Api.Bodies.Last())!["settings"]!["prebid"]!;
        prebid["buckets"]!.AsArray().Count.ShouldBe(3);
        prebid["timeoutMs"]!.GetValue<int>().ShouldBe(900);
        prebid["bidders"]![0]!["code"]!.GetValue<string>().ShouldBe("rubicon");
    }

    [Fact]
    public void A_bad_bucket_line_is_shown_and_nothing_is_saved()
    {
        var cut = Loaded<Prebid>("#pb-buckets");
        cut.Find("#pb-buckets").Change("three");
        cut.Find("form").Submit();
        cut.WaitForAssertion(() => cut.Markup.ShouldContain("write the top of the bucket"));
        Api.Calls.ShouldNotContain(("PUT", "/api/ads/settings"));
    }

    [Fact]
    public void The_bidders_page_writes_parameters_per_slot_type()
    {
        var cut = Loaded<Bidders>("#bd-code-0");
        cut.Find("#bd-code-0").GetAttribute("value").ShouldBe("rubicon");
        cut.Find("#bd-params-0").Change("top-banner: {\"zoneId\":7}\n*: {\"zoneId\":1}");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Api.Calls.ShouldContain(("PUT", "/api/ads/settings")));
        var bidder = JsonNode.Parse(Api.Bodies.Last())!["settings"]!["prebid"]!["bidders"]![0]!;
        bidder["params"]!["top-banner"]!.GetValue<string>().ShouldBe("{\"zoneId\":7}");
    }

    [Fact]
    public void The_measurement_page_shows_suggestions_and_says_when_there_is_too_little_data()
    {
        var cut = Loaded<Measurement>(".ad-table tbody tr");
        cut.Markup.ShouldContain("0.3");
        cut.Markup.ShouldContain("not enough data");
        cut.Markup.ShouldContain("rubicon");
    }

    [Fact]
    public void The_line_item_page_shows_the_plan()
    {
        var cut = Loaded<LineItems>(".ad-table tbody tr");
        cut.Markup.ShouldContain("424");
        cut.Markup.ShouldContain("ads-server: prebid 1");
        cut.Markup.ShouldContain("house needs no extra ones");
    }

    [Fact]
    public void The_line_item_page_explains_in_arabic_that_house_needs_no_line_items_of_its_own() => InCulture("ar", () =>
    {
        var cut = Loaded<LineItems>(".ad-table tbody tr");
        cut.Markup.ShouldContain("فلا يحتاج إلى بنود إضافية");
    });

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
    public void The_slots_page_toggles_placeable_offers_rail_and_between_and_saves_the_placed_limit()
    {
        var cut = Loaded<Slots>(".ad-table tbody tr");
        cut.FindAll("select option").Select(o => o.GetAttribute("value")).Distinct()
            .ShouldBe(["top-banner", "in-article", "mobile-anchor", "rail", "between", "video", "video-overlay"]);
        var rows = cut.FindAll(".ad-table tbody tr");
        var placeable = rows.Select(r => r.QuerySelector("input[aria-label=\"Placeable in designs\"]")!.HasAttribute("checked")).ToList();
        placeable.ShouldBe([true, false]); // a saved type without the field reads as placeable; the rail was saved off
        cut.Find("#ad-max-placed").GetAttribute("value").ShouldBe("4");

        cut.FindAll(".ad-table tbody tr")[0].QuerySelector("input[type=checkbox]")!.Change(false);
        cut.FindAll(".ad-table tbody tr")[1].QuerySelector("input[type=checkbox]")!.Change(true);
        cut.Find("#ad-max-placed").Change("2");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Api.Calls.ShouldContain(("PUT", "/api/ads/settings")));
        var settings = JsonNode.Parse(Api.Bodies.Last())!["settings"]!;
        settings["slots"]!.AsArray().Select(s => s!["placeable"]!.GetValue<bool>()).ShouldBe([false, true]);
        settings["placement"]!["maxPlacedPerPage"]!.GetValue<int>().ShouldBe(2);
    }

    [Fact]
    public void The_sections_page_has_no_column_for_rail_keeps_its_slot_and_names_the_overridable_kinds()
    {
        var cut = Loaded<Sections>(".ad-table tbody tr");
        cut.FindAll(".ad-table thead th").Select(h => h.TextContent).ShouldContain("top-banner");
        cut.FindAll(".ad-table thead th").Select(h => h.TextContent).ShouldNotContain("rail");
        cut.Markup.ShouldContain("replaces the rule's slots of that kind: top-banner");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Api.Calls.ShouldContain(("PUT", "/api/ads/settings")));
        JsonNode.Parse(Api.Bodies.Last())!["settings"]!["sections"]![0]!["slots"]!.AsArray().Select(s => s!.GetValue<string>()).ShouldBe(["top-banner", "rail"]);
    }

    [Fact]
    public void No_page_shows_a_user_id_or_a_post_id()
    {
        var posts = Loaded<Posts>(".ad-table tbody tr");
        posts.Markup.ShouldContain("Obituary of a poet");
        posts.Markup.ShouldContain("Mona Adel");
        posts.Find(".ad-table tbody").TextContent.ShouldNotContain("abc123");

        var general = Loaded<General>(".ad-version");
        general.WaitForAssertion(() => general.Find(".ad-version").TextContent.ShouldContain("Mona Adel"));
    }

    [Fact]
    public void The_sections_page_names_sections_and_keeps_their_ids()
    {
        Api.Settings = Api.Settings.Replace("\"section\": \"*\"", "\"section\": \"12\"");
        var cut = Loaded<Sections>(".ad-table tbody tr");
        cut.WaitForAssertion(() => cut.Find(".ad-pick__name").TextContent.ShouldBe("Sport"));
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Api.Calls.ShouldContain(("PUT", "/api/ads/settings")));
        JsonNode.Parse(Api.Bodies.Last())!["settings"]!["sections"]![0]!["section"]!.GetValue<string>().ShouldBe("12");
    }

    [Fact]
    public async Task A_picked_post_is_looked_up_again_for_its_public_id()
    {
        // The picker hands back the key and the text only.
        var id = await PickedPosts.PublicIdOfAsync(Lookups, new LookupItem("7", "Obituary of a poet"));
        id.ShouldBe("abc123");
        (await PickedPosts.PublicIdOfAsync(Lookups, new LookupItem("8", "Obituary of a poet"))).ShouldBeNull();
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
        cut.Find("label[for=ad-post]").TextContent.ShouldBe("المنشور");
        cut.FindAll(".ad-tab").Select(t => t.TextContent).ShouldContain("منشورات بلا إعلانات");
        cut.Find("#ad-reason").GetAttribute("dir").ShouldBe("auto");
    });

    [Fact]
    public void The_slots_page_shows_the_refresh_warning_and_saves_the_refresh_settings()
    {
        var cut = Loaded<Slots>(".ad-table tbody tr");
        var warning = cut.Find(".ad-refresh-warning").TextContent;
        warning.ShouldContain("off by default");
        warning.ShouldContain("Declare refresh to Google");
        warning.ShouldContain("30 seconds");
        warning.ShouldContain("viewable");
        cut.Find("#ad-refresh-on").HasAttribute("checked").ShouldBeFalse(); // a document without the block reads as off
        cut.Find("#ad-refresh-seconds").GetAttribute("value").ShouldBe("60");
        cut.Find("#ad-refresh-max").GetAttribute("value").ShouldBe("3");
        cut.FindAll("input[aria-label=Refreshable]").Select(i => i.HasAttribute("checked")).ShouldBe([false, false]);

        cut.Find("#ad-refresh-on").Change(true);
        cut.Find("#ad-refresh-seconds").Change("45");
        cut.Find("#ad-refresh-max").Change("2");
        cut.FindAll("input[aria-label=Refreshable]")[0].Change(true);
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Api.Calls.ShouldContain(("PUT", "/api/ads/settings")));
        var settings = JsonNode.Parse(Api.Bodies.Last())!["settings"]!;
        settings["refresh"]!["enabled"]!.GetValue<bool>().ShouldBeTrue();
        settings["refresh"]!["seconds"]!.GetValue<int>().ShouldBe(45);
        settings["refresh"]!["max"]!.GetValue<int>().ShouldBe(2);
        settings["slots"]!.AsArray().Select(s => s!["refreshable"]!.GetValue<bool>()).ShouldBe([true, false]);
    }

    [Fact]
    public void The_refresh_section_is_arabic_in_arabic() => InCulture("ar", () =>
    {
        var cut = Loaded<Slots>(".ad-table tbody tr");
        cut.Find("#ad-refresh-title").TextContent.ShouldBe("تحديث الإعلانات");
        cut.Find(".ad-refresh-warning").TextContent.ShouldContain("أبلغ Google");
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
