using ModularBlazor.Modules.Ads.Server.Client;

namespace ModularBlazor.Modules.Ads.Server.Designer.Blocks;

/// <summary>
/// The slot types the Ads Server offers (<c>GET /api/ads/placement/slot-types</c>) and the placement policy, as the pane
/// and the editor use them. A type that is not <see cref="SlotTypeInfo.Placeable"/> is listed so a block that uses it can
/// be reported (<c>ad-not-placeable</c>), never offered for a new block.
/// </summary>
public sealed class AdSlotTypes(IReadOnlyList<SlotTypeInfo> types, int maxPerPage, IReadOnlyDictionary<string, int> kindLimits)
{
    public static readonly AdSlotTypes Empty = new([], 0, new Dictionary<string, int>());

    public IReadOnlyList<SlotTypeInfo> All { get; } = types;

    /// <summary>The types a designer may choose for a new or changed block.</summary>
    public IEnumerable<SlotTypeInfo> Placeable => All.Where(t => t.Placeable);

    /// <summary>Ads placed in one page at most (0: not known).</summary>
    public int MaxPerPage { get; } = maxPerPage;

    /// <summary>The most blocks of a kind in a page ("top-banner": 1); a kind without an entry has no limit of its own.</summary>
    public IReadOnlyDictionary<string, int> KindLimits { get; } = kindLimits;

    public SlotTypeInfo? Find(string code) => All.FirstOrDefault(t => t.Code == code);

    public static AdSlotTypes From(PlacementSlotTypes answer) => new(
        answer.SlotTypes.Select(t => new SlotTypeInfo(t.Code, t.Kind, t.Placeable,
            t.Sizes.SelectMany(group => group.Sizes).Where(s => s.Count == 2).Select(s => (s[0], s[1])).Distinct().ToList(),
            t.Reserve.Mobile, t.Reserve.Desktop,
            (t.AmpSizes ?? []).Where(s => s.Count == 2).Select(s => (s[0], s[1])).ToList())).ToList(),
        answer.Policy.MaxPerPage,
        new Dictionary<string, int>(answer.Policy.Kinds));
}

/// <summary>One slot type: its code, kind, whether a designer may place it, its sizes (widest last) and the room it reserves.</summary>
public sealed record SlotTypeInfo(string Code, string Kind, bool Placeable, IReadOnlyList<(int Width, int Height)> Sizes,
    int ReserveMobile, int ReserveDesktop, IReadOnlyList<(int Width, int Height)> AmpSizes)
{
    /// <summary>The size shown in the pane: the type's first listed size (the smallest breakpoint's), or null.</summary>
    public (int Width, int Height)? MainSize => Sizes.Count > 0 ? Sizes[0] : null;

    /// <summary>The block data for this type: the slot, the kind and reserve snapshots, and the AMP size when the type has one.</summary>
    public AdBlockData ToBlock(int? after = null, (int Width, int Height)? amp = null)
    {
        var size = amp ?? (AmpSizes.Count > 0 ? AmpSizes[0] : ((int, int)?)null);
        return new AdBlockData(Code, Kind, AdKinds.HasAfter(Kind) ? after ?? 3 : null, ReserveMobile, ReserveDesktop,
            size?.Item1, size?.Item2);
    }
}
