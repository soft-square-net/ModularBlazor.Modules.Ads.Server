using ModularBlazor.Modules.Ads.Server.Core.Pages;
using ModularBlazor.Modules.Ads.Server.Core.Settings;
using ModularBlazor.Modules.Ads.Server.UseCases.Settings;

namespace ModularBlazor.Modules.Ads.Server.UseCases.Placement;

/// <summary>The slot types a post's design can place, and the policy limits (for the Ad slots pane and the block's editor).</summary>
public sealed record ListPlacementSlotTypesQuery : IQuery<Result<PlacementSlotTypes>>;

public sealed record PlacementSlotTypes(IReadOnlyList<PlacementSlotType> SlotTypes, PlacementLimits Policy);

/// <summary>
/// A slot type as an authoring tool needs it. <see cref="Placeable"/> false types are listed too, so a tool can tell
/// a design's slot that is no longer placeable from one that never existed. <see cref="AmpSizes"/> stays empty until AMP ads (G5).
/// </summary>
public sealed record PlacementSlotType(
    string Code,
    string Kind,
    string AdUnit,
    IReadOnlyList<SlotSizes> Sizes,
    Reserve Reserve,
    bool Placeable,
    IReadOnlyList<int[]>? AmpSizes = null);

/// <summary><see cref="MaxPerPage"/> placed slots on a page; <see cref="Kinds"/>: kinds a page has once (kind to maximum).</summary>
public sealed record PlacementLimits(int MaxPerPage, IReadOnlyDictionary<string, int> Kinds);

public sealed class PlacementHandlers(AdsSettingsReader reader) : IQueryHandler<ListPlacementSlotTypesQuery, Result<PlacementSlotTypes>>
{
    public async ValueTask<Result<PlacementSlotTypes>> Handle(ListPlacementSlotTypesQuery query, CancellationToken ct)
    {
        var settings = (await reader.CurrentAsync(ct)).Settings;
        var types = settings.Slots.Where(t => !SlotKinds.InVideo.Contains(t.Kind)).Select(t => new PlacementSlotType(t.Code, t.Kind, t.AdUnit,
            [.. t.Sizes.OrderBy(z => z.MinWidth).Select(z => new SlotSizes(z.MinWidth, [.. z.Sizes.Select(a => new[] { a.Width, a.Height })]))],
            t.Reserve, t.Placeable)).ToList();
        return new PlacementSlotTypes(types, new PlacementLimits(settings.Placement.MaxPlacedPerPage, SlotKinds.MaxPerPage));
    }
}
