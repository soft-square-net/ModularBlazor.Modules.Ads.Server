using System.Globalization;

namespace ModularBlazor.Modules.Ads.Server.Admin;

/// <summary>
/// The text forms the Prebid pages edit: price buckets ("3 0.01" per line: up to 3 USD in steps of 0.01), exchange
/// rates ("SAR 3.75"), and a bidder's parameters per slot type ("top-banner: {json}", "*" for every slot type).
/// Parsing returns what is wrong, in the order of the lines, so the page can show it before saving.
/// </summary>
public static class PrebidText
{
    public static string Buckets(IEnumerable<(decimal Max, decimal Step)> buckets) =>
        string.Join("\n", buckets.Select(b => $"{Num(b.Max)} {Num(b.Step)}"));

    public static (List<(decimal Max, decimal Step)> Buckets, List<string> Errors) ParseBuckets(string? text)
    {
        var buckets = new List<(decimal, decimal)>();
        var errors = new List<string>();
        foreach (var line in Lines(text))
        {
            var parts = line.Split([' ', '\t', ','], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 && Dec(parts[0]) is { } max && Dec(parts[1]) is { } step) buckets.Add((max, step));
            else errors.Add($"'{line}': write the top of the bucket and its step, like 3 0.01.");
        }
        return (buckets, errors);
    }

    public static string Rates(IEnumerable<(string Currency, decimal PerUsd)> rates) =>
        string.Join("\n", rates.Select(r => $"{r.Currency} {Num(r.PerUsd)}"));

    public static (List<(string Currency, decimal PerUsd)> Rates, List<string> Errors) ParseRates(string? text)
    {
        var rates = new List<(string, decimal)>();
        var errors = new List<string>();
        foreach (var line in Lines(text))
        {
            var parts = line.Split([' ', '\t', ','], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 && parts[0].Length == 3 && Dec(parts[1]) is { } rate) rates.Add((parts[0].ToUpperInvariant(), rate));
            else errors.Add($"'{line}': write a currency code and units per 1 USD, like SAR 3.75.");
        }
        return (rates, errors);
    }

    /// <summary>The signals map as text: one line per section, <c>section: id id id</c> (<c>*</c> = every section).</summary>
    public static string Signals(IEnumerable<KeyValuePair<string, IReadOnlyList<string>>> map) =>
        string.Join("\n", map.OrderBy(m => m.Key, StringComparer.Ordinal).Select(m => $"{m.Key}: {string.Join(' ', m.Value)}"));

    public static (Dictionary<string, IReadOnlyList<string>> Map, List<string> Errors) ParseSignals(string? text)
    {
        var map = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        var errors = new List<string>();
        foreach (var line in Lines(text))
        {
            var colon = line.IndexOf(':');
            var section = colon > 0 ? line[..colon].Trim() : "";
            var ids = colon > 0 ? line[(colon + 1)..].Split([' ', '\t', ','], StringSplitOptions.RemoveEmptyEntries).ToList() : [];
            if (section.Length == 0 || ids.Count == 0 || ids.Any(i => !i.All(char.IsAsciiDigit))) errors.Add($"'{line}': write a section, a colon and IAB category numbers, like news: 640 598.");
            else if (!map.TryAdd(section, ids)) errors.Add($"The section '{section}' appears more than once.");
        }
        return (map, errors);
    }

    public static string CommaList(IEnumerable<string>? items) => string.Join(", ", items ?? []);

    public static List<string> ParseCommaList(string? text) =>
        (text ?? "").Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal).ToList();

    public static string Params(IEnumerable<KeyValuePair<string, string>> parameters) =>
        string.Join("\n", parameters.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}: {p.Value}"));

    public static (Dictionary<string, string> Params, List<string> Errors) ParseParams(string? text)
    {
        var parameters = new Dictionary<string, string>(StringComparer.Ordinal);
        var errors = new List<string>();
        foreach (var line in Lines(text))
        {
            var colon = line.IndexOf(':');
            if (colon <= 0 || colon == line.Length - 1)
            {
                errors.Add($"'{Shorten(line)}': write a slot type (or *), a colon and the parameters as JSON.");
                continue;
            }
            var slot = line[..colon].Trim();
            if (!parameters.TryAdd(slot, line[(colon + 1)..].Trim())) errors.Add($"The slot type '{slot}' appears twice.");
        }
        return (parameters, errors);
    }

    private static IEnumerable<string> Lines(string? text) =>
        (text ?? "").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0);

    private static decimal? Dec(string text) =>
        decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static string Num(decimal value) => value.ToString("0.########", CultureInfo.InvariantCulture);

    private static string Shorten(string line) => line.Length <= 40 ? line : line[..40] + "…";
}
