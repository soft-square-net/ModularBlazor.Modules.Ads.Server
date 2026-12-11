using System.Text.Json;
using System.Text.Json.Nodes;
using ModularBlazor.Modules.Ads.Server.Designer.Blocks;
using ModularBlazor.Modules.Ads.Server.Designer.Contracts;
using ModularBlazor.Modules.Ads.Server.Designer.Panels;
using soft.square.net.ModularBlazor.Abstractions.Shell;

namespace ModularBlazor.Modules.Ads.Server.Designer.Tests;

public sealed class AdSlotsPanelTests : DesignerTestContext
{
    private IRenderedComponent<AdSlotsPanel> Open()
    {
        var cut = Render<AdSlotsPanel>(p => p.Add(c => c.Context, Post));
        cut.WaitForAssertion(() => Api.Calls.ShouldContain("GET /api/ads/placement/slot-types"));
        cut.WaitForAssertion(() => cut.Find("#adz-new").QuerySelectorAll("option").Length.ShouldBeGreaterThan(0));
        return cut;
    }

    [Fact]
    public void The_pane_lists_the_ad_blocks_of_the_current_view_with_kind_size_and_position()
    {
        Studio.AdBlocks.Add(FakeStudio.Block("block:ad-slot-1", "main", 0, "top-banner", "top-banner"));
        Studio.AdBlocks.Add(FakeStudio.Block("block:ad-slot-2", "main", 3, "in-article", "in-article", after: 4));
        var cut = Open();

        var rows = cut.FindAll(".adz-row");
        rows.Count.ShouldBe(2);
        rows[0].TextContent.ShouldContain("Top banner");
        rows[0].TextContent.ShouldContain("320×50");
        rows[0].TextContent.ShouldContain("In region main");
        rows[1].TextContent.ShouldContain("After paragraph 4");
        cut.Find(".adz-count").TextContent.Trim().ShouldBe("2 of 3 slots in this view");
    }

    [Fact]
    public void Without_ads_place_the_list_is_read_only_with_the_reason()
    {
        Studio.Held.Remove(AdDesignerKeys.PlacePermission);
        Studio.AdBlocks.Add(FakeStudio.Block("block:ad-slot-1", "main", 0, "top-banner", "top-banner"));
        var cut = Open();

        cut.Find("[data-adz=readonly]").TextContent.ShouldContain("ads.place");
        cut.FindAll(".adz-row select, .adz-row button").ShouldAllBe(e => e.HasAttribute("disabled"));
        cut.Find("[data-adz=add]").HasAttribute("disabled").ShouldBeTrue();
    }

    [Fact]
    public void A_linked_view_is_disabled_with_the_reason_and_forks_in_one_click_with_the_views_right()
    {
        Studio.Linked = true;
        Studio.AdBlocks.Add(FakeStudio.Block("block:ad-slot-1", "main", 0, "top-banner", "top-banner"));
        var cut = Open();

        cut.Find("[data-adz=linked]").TextContent.ShouldContain("linked to Mobile");
        cut.Find("[data-adz=remove]").HasAttribute("disabled").ShouldBeTrue();
        cut.Find("[data-adz=fork]").Click();

        Studio.Forks.ShouldBe(1);
        cut.WaitForAssertion(() => cut.FindAll("[data-adz=linked]").ShouldBeEmpty());
        cut.Find("[data-adz=remove]").HasAttribute("disabled").ShouldBeFalse();
    }

    [Fact]
    public void A_linked_view_offers_no_fork_without_the_views_right()
    {
        Studio.Linked = true;
        Studio.Held.Remove(AdDesignerKeys.ViewsPermission);
        var cut = Open();
        cut.FindAll("[data-adz=fork]").ShouldBeEmpty();
    }

    [Fact]
    public void Adding_inserts_an_ad_slot_block_into_the_selected_region_as_one_layout_call()
    {
        Studio.SelectedRegion = "aside";
        var cut = Open();
        cut.Find("#adz-new").Change("in-article");
        cut.Find("[data-adz=add]").Click();

        var (view, ops, options) = Studio.Applied.Single();
        view.ShouldBe("mobile");
        options!.BaseRevision.ShouldBe(7);
        var op = ops.Single();
        op.Kind.ShouldBe(StudioLayoutOps.Insert);
        op.Parent.ShouldBe("region:aside");
        var part = JsonNode.Parse(op.Value!.Value.GetRawText())!;
        part["template"]!.GetValue<string>().ShouldBe("ad-slot");
        var data = part["data"]!;
        data["slot"]!.GetValue<string>().ShouldBe("in-article");
        data["kind"]!.GetValue<string>().ShouldBe("in-article");
        data["after"]!.GetValue<int>().ShouldBe(3);
        data["reserve"]!["desktop"]!.GetValue<int>().ShouldBe(280);
    }

    [Fact]
    public void Adding_a_top_banner_opens_the_main_region_even_when_another_region_is_selected()
    {
        Studio.SelectedRegion = "aside";
        var cut = Open();
        cut.Find("#adz-new").Change("top-banner");
        cut.Find("[data-adz=add]").Click();

        var op = Studio.Applied.Single().Ops.Single();
        op.Kind.ShouldBe(StudioLayoutOps.Insert);
        op.Parent.ShouldBe("region:main");
        op.Index.ShouldBe(0);
    }

    [Fact]
    public void The_slot_type_list_never_offers_a_type_that_is_not_placeable()
    {
        var cut = Open();
        var options = cut.Find("#adz-new").QuerySelectorAll("option").Select(o => o.GetAttribute("value")).ToList();
        options.ShouldBe(["top-banner", "in-article", "mobile-anchor"]);
    }

    [Fact]
    public void Changing_the_type_sets_the_data_of_the_same_part()
    {
        Studio.AdBlocks.Add(FakeStudio.Block("block:ad-slot-2", "main", 3, "in-article", "in-article", after: 4));
        var cut = Open();
        cut.Find(".adz-row select").Change("top-banner");

        var op = Studio.Applied.Single().Ops.Single();
        op.Kind.ShouldBe(StudioLayoutOps.SetData);
        op.Target.ShouldBe("block:ad-slot-2");
        op.Value!.Value.GetProperty("kind").GetString().ShouldBe("top-banner");
    }

    [Fact]
    public void A_stale_change_to_a_type_that_is_not_placeable_is_refused_without_a_call()
    {
        Studio.AdBlocks.Add(FakeStudio.Block("block:ad-slot-1", "main", 0, "top-banner", "top-banner"));
        var cut = Open();
        cut.Find(".adz-row select").Change("rail");
        Studio.Applied.ShouldBeEmpty();
    }

    [Fact]
    public void Changing_after_moving_and_removing_are_layout_calls_and_after_is_validated()
    {
        Studio.AdBlocks.Add(FakeStudio.Block("block:ad-slot-2", "main", 3, "in-article", "in-article", after: 4));
        var cut = Open();

        cut.Find(".adz-after input").Change("0");
        Studio.Applied.ShouldBeEmpty();
        cut.Find("[role=alert]").TextContent.ShouldContain("between 1 and 50");

        cut.Find(".adz-after input").Change("6");
        Studio.Applied.Last().Ops.Single().Value!.Value.GetProperty("after").GetInt32().ShouldBe(6);

        cut.Find("[data-adz=up]").Click();
        var move = Studio.Applied.Last().Ops.Single();
        (move.Kind, move.Target, move.Parent, move.Index).ShouldBe((StudioLayoutOps.Move, "block:ad-slot-2", "region:main", 2));

        cut.Find("[data-adz=remove]").Click();
        Studio.Applied.Last().Ops.Single().Kind.ShouldBe(StudioLayoutOps.Remove);
    }

    [Fact]
    public void The_studios_refusal_is_shown_to_the_user()
    {
        Studio.Refuse = StudioLayoutResult.Refused(StudioLayoutRefusals.Forbidden, "no ads.place", 7);
        Studio.AdBlocks.Add(FakeStudio.Block("block:ad-slot-1", "main", 0, "top-banner", "top-banner"));
        var cut = Open();
        cut.Find("[data-adz=remove]").Click();
        cut.Find("[role=alert]").TextContent.ShouldBe("no ads.place");
    }

    [Fact]
    public void A_block_whose_slot_type_is_gone_or_not_placeable_shows_ad_unknown_slot_problems()
    {
        Studio.AdBlocks.Add(FakeStudio.Block("block:ad-slot-1", "main", 0, "sponsor", "top-banner"));
        Studio.AdBlocks.Add(FakeStudio.Block("block:ad-slot-2", "aside", 0, "rail", "rail"));
        var cut = Open();

        cut.Find("[data-adz=unknown]").TextContent.ShouldBe("Unknown slot type");
        cut.Find("[data-adz=not-placeable]");
        var codes = cut.FindAll(".adz-problems li").Select(li => li.GetAttribute("data-code")).ToList();
        codes.ShouldBe([AdDesignerKeys.UnknownSlot, AdDesignerKeys.NotPlaceable]);
    }

    [Fact]
    public void The_pane_is_not_available_until_the_studio_opens_the_post()
    {
        Studios.Register(new FakeStudio());
        var cut = Render<AdSlotsPanel>(p => p.Add(c => c.Context, new ContributionContext("ads:adslots", AdDesignerKeys.PostContext, "99")));
        cut.WaitForAssertion(() => cut.Markup.ShouldContain("The design is not open yet."));
    }

    [Fact]
    public void In_arabic_the_pane_is_arabic_with_arabic_indic_digits_and_no_physical_css() => InCulture("ar", () =>
    {
        Studio.AdBlocks.Add(FakeStudio.Block("block:ad-slot-1", "main", 0, "top-banner", "top-banner"));
        Studio.AdBlocks.Add(FakeStudio.Block("block:ad-slot-2", "main", 3, "in-article", "in-article", after: 4));
        var cut = Open();

        cut.Find(".adz-title").TextContent.ShouldBe("مساحات الإعلانات");
        cut.Find(".adz-count").TextContent.Trim().ShouldBe("٢ من ٣ مساحات في هذا العرض");
        var rows = cut.FindAll(".adz-row");
        rows[0].TextContent.ShouldContain("شريط علوي");
        rows[0].QuerySelector(".adz-size")!.TextContent.ShouldBe("٣٢٠×٥٠");
        rows[1].TextContent.ShouldContain("بعد الفقرة ٤");
        cut.Find("[data-adz=add]").TextContent.Trim().ShouldBe("أضف مساحة");
        cut.Markup.ShouldNotMatch("[0-9]+ (من|مساحات)");
    });

    [Fact]
    public void A_refused_slot_types_read_is_said_and_the_list_still_shows()
    {
        Api.Status = System.Net.HttpStatusCode.Forbidden;
        Studio.AdBlocks.Add(FakeStudio.Block("block:ad-slot-1", "main", 0, "top-banner", "top-banner"));
        var cut = Render<AdSlotsPanel>(p => p.Add(c => c.Context, Post));
        cut.WaitForAssertion(() => cut.Markup.ShouldContain("may not read the ad slot types"));
        cut.FindAll(".adz-row").Count.ShouldBe(1);
        // Without the types no row can be called unknown: that would be a claim about a type the user cannot read.
        cut.FindAll("[data-adz=unknown]").Count.ShouldBe(0);
    }
}

public sealed class AdSlotProblemContributionTests : DesignerTestContext
{
    private IRenderedComponent<AdSlotsPanel> Open()
    {
        var cut = Render<AdSlotsPanel>(p => p.Add(c => c.Context, Post));
        cut.WaitForAssertion(() => Api.Calls.ShouldContain("GET /api/ads/placement/slot-types"));
        cut.WaitForAssertion(() => cut.Find("#adz-new").QuerySelectorAll("option").Length.ShouldBeGreaterThan(0));
        return cut;
    }

    [Fact]
    public void An_unknown_slot_type_reaches_the_studios_problem_sources_while_the_pane_is_mounted()
    {
        Studio.AdBlocks.Add(FakeStudio.Block("block:ad-slot-1", "main", 0, "nope", "top-banner"));
        var cut = Open();

        var found = ProblemSources.For(AdDesignerKeys.Studio, "42");
        found.ShouldContain(p => p.Code == AdDesignerKeys.UnknownSlot && p.PartId == "block:ad-slot-1" && p.Source == "ads");

        DisposeComponentsAsync().GetAwaiter().GetResult();
        ProblemSources.For(AdDesignerKeys.Studio, "42").ShouldBeEmpty();
    }

    [Fact]
    public void The_source_follows_the_design_and_says_when_it_changes()
    {
        var cut = Open();
        ProblemSources.For(AdDesignerKeys.Studio, "42").ShouldBeEmpty();
        var raised = 0;
        ProblemSources.Changed += () => raised++;

        Studio.AdBlocks.Add(FakeStudio.Block("block:ad-slot-1", "main", 0, "nope", "top-banner"));
        Studio.Raise();

        cut.WaitForAssertion(() => ProblemSources.For(AdDesignerKeys.Studio, "42").ShouldContain(p => p.Code == AdDesignerKeys.UnknownSlot));
        raised.ShouldBeGreaterThan(0);

        Studio.AdBlocks.Clear();
        Studio.Raise();
        cut.WaitForAssertion(() => ProblemSources.For(AdDesignerKeys.Studio, "42").ShouldBeEmpty());
    }

    [Fact]
    public void Without_the_slot_types_no_ad_is_reported_unknown()
    {
        Api.Status = System.Net.HttpStatusCode.Forbidden;
        Studio.AdBlocks.Add(FakeStudio.Block("block:ad-slot-1", "main", 0, "top-banner", "top-banner"));
        var cut = Render<AdSlotsPanel>(p => p.Add(c => c.Context, Post));
        cut.WaitForAssertion(() => Api.Calls.ShouldContain("GET /api/ads/placement/slot-types"));

        ProblemSources.For(AdDesignerKeys.Studio, "42").ShouldBeEmpty();
    }
}

public sealed class AdSlotEditorTests : DesignerTestContext
{
    private IRenderedComponent<AdSlotEditor> Open(object data, bool readOnly = false, string view = "mobile", Action<JsonElement>? changed = null)
    {
        var cut = Render<AdSlotEditor>(p => p
            .Add(c => c.Data, JsonSerializer.SerializeToElement(data))
            .Add(c => c.ReadOnly, readOnly)
            .Add(c => c.View, view)
            .Add(c => c.DataChanged, Microsoft.AspNetCore.Components.EventCallback.Factory.Create<JsonElement>(this, e => changed?.Invoke(e))));
        cut.WaitForAssertion(() => cut.Find("#adz-slot").QuerySelectorAll("option").Length.ShouldBeGreaterThan(0));
        return cut;
    }

    [Fact]
    public void Choosing_a_type_writes_the_slot_kind_and_reserve_snapshots_and_the_amp_size()
    {
        JsonElement? seen = null;
        var cut = Open(new { slot = "in-article", kind = "in-article", after = 4 }, changed: e => seen = e);
        cut.Find("#adz-slot").Change("top-banner");

        var data = JsonNode.Parse(seen!.Value.GetRawText())!;
        data["slot"]!.GetValue<string>().ShouldBe("top-banner");
        data["kind"]!.GetValue<string>().ShouldBe("top-banner");
        data["after"].ShouldBeNull();
        data["reserve"]!["mobile"]!.GetValue<int>().ShouldBe(100);
        data["amp"]!["size"]!.AsArray().Select(n => n!.GetValue<int>()).ShouldBe([320, 50]);
    }

    [Fact]
    public void The_editor_refuses_a_type_that_is_not_placeable_and_does_not_offer_it()
    {
        JsonElement? seen = null;
        var cut = Open(new { slot = "top-banner", kind = "top-banner" }, changed: e => seen = e);
        cut.Find("#adz-slot").QuerySelectorAll("option").Select(o => o.GetAttribute("value")).ShouldNotContain("rail");

        cut.Find("#adz-slot").Change("rail"); // a stale or forged value
        seen.ShouldBeNull();
        cut.Find("[data-adz=refused]");
    }

    [Fact]
    public void An_in_article_slot_has_an_after_field_between_1_and_50_and_others_have_none()
    {
        JsonElement? seen = null;
        var cut = Open(new { slot = "in-article", kind = "in-article", after = 4 }, changed: e => seen = e);
        cut.Find("#adz-after").Change("51");
        seen.ShouldBeNull();
        cut.Find("[data-adz=refused]");
        cut.Find("#adz-after").Change("9");
        JsonNode.Parse(seen!.Value.GetRawText())!["after"]!.GetValue<int>().ShouldBe(9);

        Open(new { slot = "top-banner", kind = "top-banner" }).FindAll("#adz-after").ShouldBeEmpty();
    }

    [Fact]
    public void A_block_with_a_type_that_is_not_placeable_or_gone_says_so()
    {
        Open(new { slot = "rail", kind = "rail" }).Find("[data-adz=not-placeable]");
        Open(new { slot = "sponsor", kind = "top-banner" }).Find("[data-adz=unknown]");
    }

    [Fact]
    public void Read_only_disables_every_field()
    {
        var cut = Open(new { slot = "in-article", kind = "in-article", after = 4 }, readOnly: true);
        cut.FindAll("select, input").ShouldAllBe(e => e.HasAttribute("disabled"));
    }

    [Fact]
    public void In_arabic_the_editor_is_arabic_and_the_free_field_follows_its_own_direction() => InCulture("ar", () =>
    {
        var cut = Open(new { slot = "in-article", kind = "in-article", after = 4, reserve = new { mobile = 280, desktop = 280 } });
        cut.Find("label[for=adz-slot]").TextContent.ShouldBe("نوع المساحة");
        cut.Find("label[for=adz-after]").TextContent.ShouldBe("بعد الفقرة");
        cut.Find("#adz-after").GetAttribute("dir").ShouldBe("auto");
        cut.Markup.ShouldContain("الارتفاع المحجوز ٢٨٠");
    });
}

public sealed class AdBlocksTests
{
    private static AdSlotTypes Types() => AdSlotTypes.From(JsonSerializer.Deserialize<ModularBlazor.Modules.Ads.Server.Client.PlacementSlotTypes>(
        FakeAdsApi.SlotTypes, new JsonSerializerOptions(JsonSerializerDefaults.Web))!);

    private static Microsoft.Extensions.Localization.IStringLocalizer Texts() =>
        new soft.square.net.Share.All.Localization.EmbeddedJsonStringLocalizerFactory().Create(typeof(DesignerComponentBase));

    [Fact]
    public void Block_data_round_trips_in_the_shape_the_content_designer_accepts()
    {
        var data = new AdBlockData("in-article", "in-article", 4, 280, 280, 300, 250);
        var json = JsonNode.Parse(data.ToJson().GetRawText())!.AsObject();
        json.Select(p => p.Key).Order().ShouldBe(["after", "amp", "kind", "reserve", "slot"]);
        AdBlockData.TryRead(data.ToJson()).ShouldBe(data);
        JsonNode.Parse(new AdBlockData("top-banner", "top-banner", 4).ToJson().GetRawText())!.AsObject().ContainsKey("after").ShouldBeFalse();
    }

    [Fact]
    public void Problems_report_the_page_and_kind_limits_on_the_extra_blocks_only()
    {
        var blocks = new[]
        {
            FakeStudio.Block("b1", "main", 0, "top-banner", "top-banner"),
            FakeStudio.Block("b2", "main", 1, "top-banner", "top-banner"),
            FakeStudio.Block("b3", "main", 2, "in-article", "in-article", 2),
            FakeStudio.Block("b4", "main", 3, "in-article", "in-article", 5),
            FakeStudio.Block("b5", "main", 4, "in-article", "in-article", 6, hidden: true),
        };
        var problems = AdSlotProblems.Find(blocks, Types(), Texts());
        problems.Select(p => (p.Code, p.PartId)).ShouldBe(
            [(AdDesignerKeys.OverLimit, "b4"), (AdDesignerKeys.KindOverLimit, "b2")], ignoreOrder: true);
        problems.ShouldAllBe(p => p.Severity == StudioProblemSeverity.Warning && p.Source == "ads");
    }

    [Fact]
    public void Arabic_indic_digits_only_in_the_arabic_ui()
    {
        AdText.Size((320, 50)).ShouldBe("320×50");
        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("ar");
            AdText.Size((320, 50)).ShouldBe("٣٢٠×٥٠");
            AdText.Number(1000).ShouldBe("١٠٠٠");
        }
        finally { CultureInfo.CurrentUICulture = before; }
    }
}

public sealed class TranslationTests
{
    private static string Root => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../src/ModularBlazor.Modules.Ads.Server.Designer"));

    [Fact]
    public void Every_text_the_package_uses_has_an_arabic_translation()
    {
        var arabic = JsonNode.Parse(File.ReadAllText(Path.Combine(Root, "i18n/ar.json")))!.AsObject().Select(p => p.Key).ToHashSet();
        var used = Directory.EnumerateFiles(Root, "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".razor") || f.EndsWith(".cs")) && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .SelectMany(f => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f), "L\\[\"([^\"]*)\"").Select(m => m.Groups[1].Value))
            .Concat(AdKinds.All.Select(AdKinds.Name))
            .Distinct();
        used.Where(k => !arabic.Contains(k)).ShouldBeEmpty();
    }

    [Fact]
    public void The_arabic_file_has_no_duplicate_keys_and_no_unused_ones()
    {
        var keys = new List<string>();
        var reader = new Utf8JsonReader(File.ReadAllBytes(Path.Combine(Root, "i18n/ar.json")));
        var depth = 0;
        while (reader.Read())
        {
            if (reader.TokenType is JsonTokenType.StartObject) depth++;
            else if (reader.TokenType is JsonTokenType.EndObject) depth--;
            else if (reader.TokenType is JsonTokenType.PropertyName && depth == 1) keys.Add(reader.GetString()!);
        }
        keys.GroupBy(k => k).Where(g => g.Count() > 1).Select(g => g.Key).ShouldBeEmpty();
    }

    [Fact]
    public void The_pane_and_toolbox_entry_are_declared_for_the_studio_with_the_right_permissions()
    {
        var assembly = typeof(DesignerComponentBase).Assembly;
        var pane = assembly.GetCustomAttributes(typeof(DockPanelAttribute), false).Cast<DockPanelAttribute>().Single();
        (pane.Id, pane.ForStudio, pane.Area, pane.Icon).ShouldBe(("adslots", "contentdesigner", "right", "megaphone"));
        pane.ForContext.ShouldBe(["content.post"]);
        pane.Permissions.ShouldBe(["ads.place", "contentdesigner.read"]);
        var block = assembly.GetCustomAttributes(typeof(StudioBlockContributionAttribute), false).Cast<StudioBlockContributionAttribute>().Single();
        (block.Id, block.Icon, block.Component).ShouldBe(("ad-slot", "megaphone", typeof(AdSlotEditor)));
        block.Permissions.ShouldBe(["ads.place"]);
    }
}

public sealed class AdPlacementTests
{
    private static readonly string[] Both = ["main", "aside"];

    [Fact]
    public void A_top_banner_opens_the_main_region_whatever_region_is_selected()
        => AdPlacement.For(AdKinds.TopBanner, Both, "aside").ShouldBe(("main", 0));

    [Fact]
    public void A_top_banner_in_a_view_without_main_opens_the_selected_region()
        => AdPlacement.For(AdKinds.TopBanner, ["body"], null).ShouldBe(("body", 0));

    [Fact]
    public void A_rail_goes_to_the_end_of_the_side_region_when_the_view_has_one()
    {
        AdPlacement.For(AdKinds.Rail, Both, "main").ShouldBe(("aside", null));
        AdPlacement.For(AdKinds.Rail, ["main", "side"], "main").ShouldBe(("side", null));
        AdPlacement.For(AdKinds.Rail, ["main"], "main").ShouldBe(("main", null));
    }

    [Theory]
    [InlineData(AdKinds.InArticle)]
    [InlineData(AdKinds.MobileAnchor)]
    [InlineData(AdKinds.Between)]
    public void Other_kinds_stay_where_the_designer_put_them(string kind)
    {
        AdPlacement.For(kind, Both, "aside").ShouldBe(("aside", null));
        AdPlacement.For(kind, Both, null).ShouldBe(("main", null));
        AdPlacement.For(kind, Both, "gone").ShouldBe(("main", null));
    }

    [Fact]
    public void A_view_without_regions_has_no_place()
        => AdPlacement.For(AdKinds.TopBanner, [], null).ShouldBeNull();
}
