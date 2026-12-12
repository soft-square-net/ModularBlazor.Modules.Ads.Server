namespace ModularBlazor.Modules.Ads.Server.Designer.Blocks;

/// <summary>The five slot kinds an ad block can have (the Content Designer's <c>ad-slot</c> template checks the same names).</summary>
public static class AdKinds
{
    public const string TopBanner = "top-banner";
    public const string InArticle = "in-article";
    public const string MobileAnchor = "mobile-anchor";
    public const string Rail = "rail";
    public const string Between = "between";

    public static readonly IReadOnlyList<string> All = [TopBanner, InArticle, MobileAnchor, Rail, Between];

    /// <summary>The English name; <c>i18n/ar.json</c> has the Arabic («شريط علوي»).</summary>
    public static string Name(string kind) => kind switch
    {
        TopBanner => "Top banner",
        InArticle => "In article",
        MobileAnchor => "Mobile anchor",
        Rail => "Side rail",
        Between => "Between blocks",
        _ => kind,
    };

    /// <summary>Only an in-article slot has a paragraph to follow.</summary>
    public static bool HasAfter(string kind) => kind == InArticle;

    /// <summary>The kinds that need room reserved so the page does not shift when the ad loads.</summary>
    public static bool NeedsReserve(string kind) => kind is TopBanner or InArticle or Rail or Between;
}
