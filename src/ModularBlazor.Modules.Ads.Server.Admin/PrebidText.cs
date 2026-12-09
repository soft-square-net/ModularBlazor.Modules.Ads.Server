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
