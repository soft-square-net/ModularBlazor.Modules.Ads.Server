using System.Text.Json;

namespace ModularBlazor.Modules.Ads.Server.Designer.Contracts;

/// <summary>
/// What the Ad slots pane needs to read from the open studio and the platform's <c>IStudioHandle</c> does not give: the
/// blocks of one template in the view being designed, the mode of that view, the regions to place into and the rights the
/// user holds. The studio's handle implements it (A2-4); the pane asks <c>handle as IStudioDesignView</c> and shows
/// "the design is not open yet" when it is null. Writing goes through <c>IStudioHandle.ApplyLayoutAsync</c>.
/// <para>
/// <b>Provisional home</b>, like <see cref="StudioBlockContributionAttribute"/>: it names nothing about ads except the
/// template id the caller passes, so A2-4 can move it to the platform's Abstractions.
/// </para>
/// </summary>
public interface IStudioDesignView
{
    /// <summary>The view being designed ("desktop", "tablet", "mobile", "amp").</summary>
    string View { get; }

    /// <summary>
    /// True when the view follows another view's design (Linked): its blocks cannot be changed here, only in the view it
    /// follows or after a fork.
    /// </summary>
    bool Linked { get; }

    /// <summary>The view a Linked view follows ("mobile"), else null.</summary>
    string? LinkedTo { get; }

    /// <summary>Whether the user holds a block permission such as "ads.place" for this post (the server still decides).</summary>
    bool HoldsPermission(string permission);

    /// <summary>The blocks of <paramref name="template"/> in <see cref="View"/>, in region order.</summary>
    IReadOnlyList<StudioBlock> Blocks(string template);

    /// <summary>The ids of the regions a block can be placed in, in the view ("main", "aside").</summary>
    IReadOnlyList<string> Regions { get; }

    /// <summary>The region the selection is in or is, else null.</summary>
    string? SelectedRegion { get; }

    /// <summary>
    /// Makes the Linked view Own (the studio's fork command), after which it can be arranged. False: the user may not
    /// (no contentdesigner.views) or the studio refused; the studio shows why.
    /// </summary>
    Task<bool> ForkAsync(CancellationToken cancellationToken = default);
}

/// <summary>One block of a template in the view.</summary>
/// <param name="PartId">The studio's part id ("block:ad-slot-3").</param>
/// <param name="RegionId">The region it is in ("main"), without the "region:" prefix.</param>
/// <param name="Index">Its position among the region's parts.</param>
/// <param name="Data">The block's data as the design holds it.</param>
/// <param name="Hidden">True when the view hides it (it is still in the design).</param>
public sealed record StudioBlock(string PartId, string RegionId, int Index, JsonElement Data, bool Hidden = false);
