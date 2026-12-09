using System.Globalization;
using ModularBlazor.Modules.Ads.Server.Client;

namespace ModularBlazor.Modules.Ads.Server.Admin;

/// <summary>Sizes per breakpoint as one line of text: <c>0: 320x50 320x100 | 768: 728x90 970x250</c>.</summary>
public static class SlotSizesText
{
    public static string Format(IEnumerable<SizeSet> sets) =>
        string.Join(" | ", sets.OrderBy(s => s.MinWidth).Select(s => $"{s.MinWidth}: {string.Join(' ', s.Sizes.Select(z => $"{z.Width}x{z.Height}"))}"));

    public static bool TryParse(string? text, out List<SizeSet> sets)
    {
        sets = [];
        foreach (var part in (text ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var colon = part.IndexOf(':');
            if (colon < 0 || !int.TryParse(part[..colon].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var width)) return false;
            var sizes = new List<AdSize>();
            foreach (var size in part[(colon + 1)..].Split([' ', ','], StringSplitOptions.RemoveEmptyEntries))
            {
                var wh = size.ToLowerInvariant().Split('x');
                if (wh.Length != 2 || !int.TryParse(wh[0], NumberStyles.None, CultureInfo.InvariantCulture, out var w)
                    || !int.TryParse(wh[1], NumberStyles.None, CultureInfo.InvariantCulture, out var h)) return false;
                sizes.Add(new AdSize { Width = w, Height = h });
            }
            if (sizes.Count == 0) return false;
            sets.Add(new SizeSet { MinWidth = width, Sizes = sizes });
        }
        return sets.Count > 0;
    }
}

/// <summary>Small text helpers of the pages.</summary>
public static class AdsText
{
    /// <summary>Words separated by spaces, commas (also the Arabic comma), tabs or new lines.</summary>
    public static IEnumerable<string> Words(string? text) =>
        (text ?? "").Split([' ', ',', '،', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
