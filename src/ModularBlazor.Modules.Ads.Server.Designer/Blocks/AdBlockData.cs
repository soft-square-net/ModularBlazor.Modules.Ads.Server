using System.Text.Json;
using System.Text.Json.Nodes;

namespace ModularBlazor.Modules.Ads.Server.Designer.Blocks;

/// <summary>
/// The data of an <c>ad-slot</c> block: <c>{ slot, kind, after?, reserve?: {mobile, desktop}, amp?: {size: [w, h]} }</c>.
/// <see cref="Kind"/>, the reserve and the AMP size are snapshots of the slot type, written here so the canvas and the
/// Writer's view need no call to Ads; the Ads Server's configuration is the truth at publish and page time. The
/// Content Designer refuses unknown keys, so this writes exactly these.
/// </summary>
public sealed record AdBlockData(string Slot, string Kind, int? After = null, int? ReserveMobile = null, int? ReserveDesktop = null,
    int? AmpWidth = null, int? AmpHeight = null)
{
    public const int MaxAfter = 50;
    public const int MaxReserve = 1000;

    /// <summary>The data as JSON, in the shape the design holds.</summary>
    public JsonElement ToJson()
    {
        var node = new JsonObject { ["slot"] = Slot, ["kind"] = Kind };
        if (After is { } after && AdKinds.HasAfter(Kind)) node["after"] = after;
        if (ReserveMobile is { } m && ReserveDesktop is { } d) node["reserve"] = new JsonObject { ["mobile"] = m, ["desktop"] = d };
        if (AmpWidth is { } w && AmpHeight is { } h) node["amp"] = new JsonObject { ["size"] = new JsonArray(w, h) };
        return JsonSerializer.SerializeToElement(node);
    }

    /// <summary>Reads block data; null when it has no slot or kind (a block the design holds in another shape).</summary>
    public static AdBlockData? TryRead(JsonElement data)
    {
        if (data.ValueKind != JsonValueKind.Object) return null;
        var slot = Text(data, "slot");
        var kind = Text(data, "kind");
        if (slot is null || kind is null) return null;
        int? mobile = null, desktop = null, ampW = null, ampH = null;
        if (data.TryGetProperty("reserve", out var reserve) && reserve.ValueKind == JsonValueKind.Object)
        {
            mobile = Number(reserve, "mobile");
            desktop = Number(reserve, "desktop");
        }
        if (data.TryGetProperty("amp", out var amp) && amp.ValueKind == JsonValueKind.Object
            && amp.TryGetProperty("size", out var size) && size.ValueKind == JsonValueKind.Array && size.GetArrayLength() == 2
            && size[0].TryGetInt32(out var w) && size[1].TryGetInt32(out var h))
            (ampW, ampH) = (w, h);
        return new AdBlockData(slot, kind, Number(data, "after"), mobile, desktop, ampW, ampH);
    }

    /// <summary>The block's reserved height for a view, as the canvas draws it (mobile height in Mobile and Tablet).</summary>
    public int? ReservedHeight(string view) => view == "desktop" ? ReserveDesktop : ReserveMobile;

    private static string? Text(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s : null;

    private static int? Number(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : null;
}
