namespace ModularBlazor.Modules.Ads.Server.Designer.Contracts;

/// <summary>The names this package shares with the studio: plain strings, no reference to the Content Designer.</summary>
public static class AdDesignerKeys
{
    /// <summary>The studio's key (the Content Designer declares the same string).</summary>
    public const string Studio = "contentdesigner";

    /// <summary>The page context the pane is for (a post).</summary>
    public const string PostContext = "content.post";

    /// <summary>The block template id the Content Designer registered in its block catalog.</summary>
    public const string Template = "ad-slot";

    /// <summary>Declared by the Ads module: place, change, move and remove ad blocks.</summary>
    public const string PlacePermission = "ads.place";

    /// <summary>The Content Designer's read right: the pane lists the blocks read-only with it.</summary>
    public const string ReadPermission = "contentdesigner.read";

    /// <summary>The right to fork a Linked view into an Own one.</summary>
    public const string ViewsPermission = "contentdesigner.views";

    /// <summary>The Problems codes this package reports (see <see cref="AdSlotProblems"/>).</summary>
    public const string UnknownSlot = "ad-unknown-slot";
    public const string NotPlaceable = "ad-not-placeable";
    public const string OverLimit = "ad-over-limit";
    public const string KindOverLimit = "ad-kind-over-limit";
}
