using ModularBlazor.Modules.Ads.Server.Admin.Pages;

namespace ModularBlazor.Modules.Ads.Server.Admin.Tests;

/// <summary>
/// The Notes page against a fake API (bUnit): it reads the first page, opens the form, and shows every text in the
/// user's language, with what users type marked dir="auto". Golden/notes.{culture}.html hold its markup.
/// </summary>
public sealed class NotesPageTests : AdsTestContext
{
    private IRenderedComponent<Notes> Loaded()
    {
        var cut = Render<Notes>();
        cut.WaitForAssertion(() => cut.Find(".mn-pager span").TextContent.ShouldNotBeEmpty());
        return cut;
    }

    [Fact]
    public void It_reads_the_first_page_of_notes()
    {
        var cut = Loaded();

        Api.Calls.ShouldBe([("GET", "/api/ads/notes?page=1&pageSize=20")]);
        cut.Find(".mn-pager span").TextContent.ShouldBe("Page 1 of 1 (2 notes)");
    }

    [Fact]
    public void New_note_opens_an_empty_form_whose_fields_follow_what_is_typed()
    {
        var cut = Loaded();

        cut.FindAll(".mn-actions button").Single(b => b.TextContent == "New note").Click();

        cut.Find(".mn-card h2").TextContent.ShouldBe("New note");
        cut.Find("#mn-title").GetAttribute("dir").ShouldBe("auto");
        cut.Find("#mn-body").GetAttribute("dir").ShouldBe("auto");
    }

    [Fact]
    public void In_arabic_every_text_is_arabic() => InCulture("ar", () =>
    {
        var cut = Loaded();

        cut.Find(".mn-pager span").TextContent.ShouldBe("الصفحة 1 من 1 (2 ملاحظة)");
        cut.FindAll(".mn-actions button").Select(b => b.TextContent.Trim()).ShouldBe(["بحث", "ملاحظة جديدة"]);
        cut.Find("label[for=mn-search]").TextContent.ShouldBe("بحث");
    });

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void The_page_matches_its_golden_file(string culture) => InCulture(culture, () =>
    {
        var cut = Loaded();
        cut.FindAll(".mn-actions button").Last().Click(); // New note: the form too

        Golden.Match($"notes.{culture}", cut.Markup);
    });
}
