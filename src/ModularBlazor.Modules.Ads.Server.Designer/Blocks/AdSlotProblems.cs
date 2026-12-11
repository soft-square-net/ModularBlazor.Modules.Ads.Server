using Microsoft.Extensions.Localization;
using ModularBlazor.Modules.Ads.Server.Designer.Contracts;
using soft.square.net.ModularBlazor.Abstractions.Shell;

namespace ModularBlazor.Modules.Ads.Server.Designer.Blocks;

/// <summary>
/// The checks of ad blocks that need the Ads Server's slot types, so the Content Designer's own publish check cannot make
/// them (it knows no slot types). They show in the pane and, through the studio's problem contribution (A2-4), in the
/// Problems list, with <see cref="StudioProblem.Source"/> "ads".
/// </summary>
public static class AdSlotProblems
{
    public const string Source = "ads";

    public static IReadOnlyList<StudioProblem> Find(IReadOnlyList<StudioBlock> blocks, AdSlotTypes types, IStringLocalizer L)
    {
        var problems = new List<StudioProblem>();
        var shown = new List<(StudioBlock Block, AdBlockData Data)>();
        foreach (var block in blocks)
        {
            if (AdBlockData.TryRead(block.Data) is not { } data) continue;
            var type = types.Find(data.Slot);
            if (type is null)
                problems.Add(Warn(AdDesignerKeys.UnknownSlot, L["The ad slot type {0} no longer exists. The page will not show this ad.", data.Slot], block));
            else if (!type.Placeable)
                problems.Add(Warn(AdDesignerKeys.NotPlaceable, L["The ad slot type {0} is no longer open for placing in designs. The page will not show this ad.", data.Slot], block));
            else if (!block.Hidden)
                shown.Add((block, data));
        }

        if (types.MaxPerPage > 0)
            foreach (var extra in shown.Skip(types.MaxPerPage))
                problems.Add(Warn(AdDesignerKeys.OverLimit,
                    L["The page shows at most {0} placed ads; this one will be left out.", AdText.Number(types.MaxPerPage)], extra.Block));

        foreach (var group in shown.GroupBy(s => s.Data.Kind))
            if (types.KindLimits.TryGetValue(group.Key, out var limit) && limit > 0)
                foreach (var extra in group.Skip(limit))
                    problems.Add(Warn(AdDesignerKeys.KindOverLimit,
                        L["The page shows at most {0} of this kind ({1}); this one will be left out.", AdText.Number(limit), L[AdKinds.Name(group.Key)]], extra.Block));

        return problems;
    }

    private static StudioProblem Warn(string code, string message, StudioBlock block) =>
        new(code, message, StudioProblemSeverity.Warning, block.PartId, Source: Source);
}
