namespace ModularBlazor.Modules.Ads.Server.Designer.Blocks;

/// <summary>
/// Where the pane's "add" puts a new ad block: the same rule as the studio toolbox (an ad is placed by its kind). A top
/// banner opens the <c>main</c> region (the Site shows it before the body), a rail goes to the end of the side region when
/// the view has one, every other kind stays in the region the designer selected. Pure, so it is tested without a studio.
/// </summary>
public static class AdPlacement
{
    private static readonly string[] SideRegions = ["side", "aside"];

    /// <param name="regions">The region ids of the view being designed.</param>
    /// <param name="selected">The region the designer selected, if any.</param>
    /// <returns>The region and the index (<c>null</c> = the end of the region); <c>null</c> when the view has no region.</returns>
    public static (string Region, int? Index)? For(string kind, IReadOnlyList<string> regions, string? selected)
    {
        var put = selected is not null && regions.Contains(selected) ? selected : regions.FirstOrDefault();
        if (put is null) return null;
        switch (kind)
        {
            case AdKinds.TopBanner:
                return (regions.Contains("main") ? "main" : put, 0);
            case AdKinds.Rail:
                var side = SideRegions.FirstOrDefault(regions.Contains);
                return side is null ? (put, null) : (side, null);
            default:
                return (put, null);
        }
    }
}
