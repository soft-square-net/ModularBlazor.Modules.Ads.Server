using soft.square.net.ModularBlazor.Abstractions.Shell;
using ModularBlazor.Modules.Ads.Server.Admin.Panels;

namespace ModularBlazor.Modules.Ads.Server.Admin.Tests;

/// <summary>
/// The studio pane against the platform's own <see cref="StudioHandleRegistry"/> (what the host registers as
/// <see cref="IStudioHandles"/>) and a fake session: it binds when the studio opens the post, follows the selection and
/// acts only through <see cref="IStudioHandle.ApplyLayoutAsync"/>. Golden/studio-panel.{culture}.html hold its markup.
/// </summary>
public sealed class StudioPanelTests : AdsTestContext
{
    private readonly StudioHandleRegistry _studios = new();

    public StudioPanelTests() => Services.AddSingleton<IStudioHandles>(_studios);

    private IRenderedComponent<StudioPanel> Pane(string? postId = "42") =>
        Render<StudioPanel>(p => p.Add(x => x.Context, new ContributionContext("ads:studio", "content.post", postId)));

    private FakeStudioHandle Opened(string postId = "42")
    {
        var handle = new FakeStudioHandle(postId);
        _studios.Register(handle);
        return handle;
    }

    [Fact]
    public void Without_a_post_it_says_so() =>
        Pane(postId: null).Find("p").TextContent.ShouldBe("Open a post to see its design here.");

    [Fact]
    public void It_binds_when_the_studio_opens_the_post()
    {
        var cut = Pane();
        cut.Find("p").TextContent.ShouldBe("The design is not open yet.");

        var handle = Opened();
        handle.Select("content:lead");

        cut.WaitForAssertion(() => cut.FindAll("dd").Select(d => d.TextContent).ShouldBe(["desktop", "ar", "content:lead"]));
    }

    [Fact]
    public void Hide_applies_one_operation_on_the_revision_it_saw()
    {
        var handle = Opened();
        handle.Select("content:lead");
        var cut = Pane();

        cut.Find("button").Click();

        var (view, ops, options) = handle.Layouts.ShouldHaveSingleItem();
        view.ShouldBe(StudioViews.Desktop);
        ops.ShouldBe([StudioLayoutOp.Hide("content:lead")]);
        options!.BaseRevision.ShouldBe(7);
        options.Source.ShouldBe("ModularBlazor.Modules.Ads.Server.Admin");
    }

    [Fact]
    public void A_refusal_shows_the_studio_s_reason()
    {
        var handle = Opened();
        handle.Select("content:lead");
        handle.Refuse = "You may not arrange this post.";
        var cut = Pane();

        cut.Find("button").Click();

        cut.WaitForAssertion(() => cut.Find("[role=status]").TextContent.ShouldBe("You may not arrange this post."));
    }

    [Fact]
    public void Nothing_selected_nothing_to_hide()
    {
        Opened();
        Pane().Find("button").HasAttribute("disabled").ShouldBeTrue();
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void The_pane_matches_its_golden_file(string culture) => InCulture(culture, () =>
    {
        var handle = Opened();
        handle.Select("content:lead");
        handle.AllProblems.Add(new("required", "The lead image needs its alt text.", StudioProblemSeverity.Problem, "content:lead"));
        handle.AllProblems.Add(new("contrast", "Low contrast.", StudioProblemSeverity.Warning, "content:lead"));

        Golden.Match($"studio-panel.{culture}", Pane().Markup);
    });
}
