using System.Text.Json.Nodes;
using ModularBlazor.Modules.Ads.Server.Admin.Pages;
using soft.square.net.ModularBlazor.Abstractions;

namespace ModularBlazor.Modules.Ads.Server.Admin.Tests;

/// <summary>The Video ads page: it writes the video part of the settings and leaves the rest as it was.</summary>
public sealed class VideoPageTests : AdsTestContext
{
    private const string VideoTypes = """
        { "code": "video", "kind": "video", "adUnit": "{section}/video", "sizes": [ { "minWidth": 0, "sizes": [ { "width": 1280, "height": 720 } ] } ], "reserve": { "mobile": 0, "desktop": 0 }, "placeable": false },
        { "code": "video-overlay", "kind": "video-overlay", "adUnit": "{section}/video-overlay", "sizes": [ { "minWidth": 0, "sizes": [ { "width": 468, "height": 60 } ] } ], "reserve": { "mobile": 0, "desktop": 0 }, "placeable": false }
        """;

    private void Give(string? video = null)
    {
        var node = JsonNode.Parse(Api.Settings)!;
        foreach (var type in JsonNode.Parse($"[{VideoTypes}]")!.AsArray()) node["settings"]!["slots"]!.AsArray().Add(type!.DeepClone());
        if (video is not null) node["settings"]!["video"] = JsonNode.Parse(video);
        Api.Settings = node.ToJsonString();
    }

    private IRenderedComponent<Videos> Open()
    {
        var cut = Render<Videos>();
        cut.WaitForAssertion(() => cut.FindAll("#av-on").ShouldNotBeEmpty());
        return cut;
    }

    private JsonNode Save(IRenderedComponent<Videos> cut)
    {
        cut.Find("form").Submit();
        cut.WaitForAssertion(() => Api.Calls.ShouldContain(("PUT", "/api/ads/settings")));
        return JsonNode.Parse(Api.Bodies.Last())!["settings"]!;
    }

    [Fact]
    public void A_saved_rule_is_shown_and_saved_back_as_it_was()
    {
        const string saved = """
            { "enabled": true, "google": false, "imageSeconds": 6, "policy": { "minGap": 90, "skippable": false, "skipAfter": 5, "maxNonSkippable": 15 },
              "rules": [ { "section": "12", "minSeconds": 180, "off": false, "breaks": [ { "at": "start", "slot": "video", "seconds": 15 },
                           { "at": "1:05:00", "slot": "video", "seconds": 15 }, { "at": "50%", "slot": "video-overlay", "seconds": 20 }, { "at": "end", "slot": "video", "seconds": 15 } ] },
                         { "section": "*", "minSeconds": 0, "off": true, "breaks": [] } ] }
            """;
        Give(saved);
        var cut = Open();
        cut.WaitForAssertion(() => cut.Markup.ShouldContain("Sport")); // the section by its name
        cut.Markup.ShouldContain("All other sections");
        cut.Find("#av-skip").HasAttribute("disabled").ShouldBeTrue();

        var video = Save(cut)["video"]!;
        JsonNode.DeepEquals(video, JsonNode.Parse(saved)).ShouldBeTrue(video.ToJsonString());
    }

    [Fact]
    public void A_new_rule_starts_with_a_break_before_the_video_and_takes_an_overlay_at_a_time()
    {
        Give();
        var cut = Open();
        cut.Find("#av-on").Change(true);
        cut.Find("#av-add-rule").Click();
        cut.FindAll(".ad-group button").Single(b => b.TextContent == "Add a break").Click();
        cut.FindAll("select[aria-label=\"Slot type\"]")[1].Change("video-overlay");
        cut.FindAll("select[aria-label=\"When\"]")[1].Change("start"); // an overlay cannot be there: the option is off, a browser never sends it
        cut.FindAll("select[aria-label=\"When\"]")[1].Change("time");
        cut.Find("input.ad-time").Change("0:45");

        var settings = Save(cut);
        settings["video"]!["enabled"]!.GetValue<bool>().ShouldBeTrue();
        var rule = settings["video"]!["rules"]!.AsArray().ShouldHaveSingleItem()!;
        rule["section"]!.GetValue<string>().ShouldBe("*");
        rule["breaks"]!.AsArray().Select(b => $"{b!["at"]} {b["slot"]}").ShouldBe(["start video", "0:45 video-overlay"]);
        settings["prebid"]!["pbsUrl"]!.GetValue<string>().ShouldBe("https://pbs.example.com"); // the rest is kept
    }

    [Fact]
    public void Choosing_an_overlay_moves_a_break_off_the_start_of_the_video()
    {
        Give();
        var cut = Open();
        cut.Find("#av-add-rule").Click();
        cut.Find("select[aria-label=\"Slot type\"]").Change("video-overlay");
        cut.Find("input.ad-time").GetAttribute("value").ShouldBe("0:30");
        cut.FindAll("select[aria-label=\"When\"] option").Where(o => o.HasAttribute("disabled")).Select(o => o.GetAttribute("value")).ShouldBe(["start", "end"]);
    }

    [Fact]
    public void Settings_from_before_video_ads_are_offered_the_video_slot_types()
    {
        Api.Starter = $$"""{ "slots": [ {{VideoTypes}} ] }""";
        var cut = Open();
        cut.FindAll("#av-add-rule").ShouldBeEmpty();
        cut.Find("#av-add-types").Click();
        cut.WaitForAssertion(() => cut.FindAll("#av-add-rule").ShouldNotBeEmpty());
        Save(cut)["slots"]!.AsArray().Select(s => s!["code"]!.GetValue<string>()).ShouldBe(["top-banner", "rail", "video", "video-overlay"]);
    }

    [Fact]
    public void A_section_is_picked_by_name()
    {
        Give();
        Dialogs.ShowAsync("Module.Taxonomies/pick-terms", Arg.Any<object?>(), Arg.Any<DialogOptions?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(DialogResult.Ok(new PickerResult(["12"], [new PickedItem("12", "Sport")]))));
        var cut = Open();
        cut.Find("#av-add-rule").Click();
        cut.FindAll(".ad-pick button").First().Click();
        cut.WaitForAssertion(() => cut.Find(".ad-pick__name").TextContent.ShouldBe("Sport"));
        Save(cut)["video"]!["rules"]![0]!["section"]!.GetValue<string>().ShouldBe("12");
    }

    [Fact]
    public void The_sections_and_slots_pages_know_the_video_kinds()
    {
        Give();
        var sections = Render<Sections>();
        sections.WaitForAssertion(() => sections.FindAll(".ad-table thead th").ShouldNotBeEmpty());
        sections.FindAll(".ad-table thead th").Select(h => h.TextContent).ShouldNotContain("video");

        var slots = Render<Slots>();
        slots.WaitForAssertion(() => slots.FindAll(".ad-table tbody tr").Count.ShouldBe(4));
        slots.FindAll(".ad-table tbody tr")[2].QuerySelector("select")!.GetAttribute("value").ShouldBe("video");
        slots.FindAll(".ad-table tbody tr")[2].QuerySelectorAll("input[type=checkbox][disabled]").Length.ShouldBe(2);
    }

    [Fact]
    public void The_page_is_in_arabic_for_an_arabic_user() => InCulture("ar", () =>
    {
        Give();
        var cut = Open();
        cut.Markup.ShouldContain("عرض إعلانات في الفيديو");
        cut.Find("#av-add-rule").Click();
        cut.Markup.ShouldContain("قبل الفيديو");
    });
}
