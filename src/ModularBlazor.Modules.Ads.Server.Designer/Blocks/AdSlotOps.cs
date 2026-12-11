using System.Text.Json;
using System.Text.Json.Nodes;
using ModularBlazor.Modules.Ads.Server.Designer.Contracts;
using soft.square.net.ModularBlazor.Abstractions.Shell;

namespace ModularBlazor.Modules.Ads.Server.Designer.Blocks;

/// <summary>
/// The studio layout operations of the pane's buttons. Each list is applied through <c>IStudioHandle.ApplyLayoutAsync</c>, so
/// it is one Undo step and all or nothing. The platform has no "set a block's data" operation, so a change is a Remove and an
/// Insert at the same place (the block gets a new part id); A2-4 can add the operation and this switches to it.
/// </summary>
public static class AdSlotOps
{
    public const string RegionPrefix = "region:";

    public static StudioLayoutOp Add(string regionId, int? index, AdBlockData data) =>
        StudioLayoutOp.Insert(RegionPrefix + regionId, index, Part(data));

    public static IReadOnlyList<StudioLayoutOp> Change(StudioBlock block, AdBlockData data) =>
        [StudioLayoutOp.Remove(block.PartId), StudioLayoutOp.Insert(RegionPrefix + block.RegionId, block.Index, Part(data))];

    public static IReadOnlyList<StudioLayoutOp> Move(StudioBlock block, int delta) =>
        [StudioLayoutOp.Move(block.PartId, RegionPrefix + block.RegionId, Math.Max(0, block.Index + delta))];

    public static IReadOnlyList<StudioLayoutOp> Remove(StudioBlock block) => [StudioLayoutOp.Remove(block.PartId)];

    /// <summary>The insert's value: <c>{ "template": "ad-slot", "data": {...} }</c>.</summary>
    public static JsonElement Part(AdBlockData data) => JsonSerializer.SerializeToElement(
        new JsonObject { ["template"] = AdDesignerKeys.Template, ["data"] = JsonNode.Parse(data.ToJson().GetRawText()) });
}
