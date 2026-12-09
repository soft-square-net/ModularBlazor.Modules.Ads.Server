using System.Text;
using System.Text.RegularExpressions;

namespace ModularBlazor.Modules.Ads.Server.Core.Settings;

/// <summary>
/// ads.txt (IAB 1.1): the Google line made from the AdSense publisher id, then the admin's lines, without duplicates.
/// </summary>
public static partial class AdsTxt
{
    /// <summary>Google's certification authority id, the fourth field of every google.com line.</summary>
    public const string GoogleCertificationId = "f08c47fec0942fa0";

    /// <summary>
    /// A record (<c>domain, account, DIRECT|RESELLER[, cert]</c>), a variable (<c>OWNERDOMAIN=…</c>,
    /// <c>MANAGERDOMAIN=…</c>, <c>CONTACT=…</c>, <c>SUBDOMAIN=…</c>, <c>INVENTORYPARTNERDOMAIN=…</c>) or a <c>#</c> comment.
    /// </summary>
    public static bool IsValidLine(string? line)
    {
        if (string.IsNullOrWhiteSpace(line) || line.Length > 500 || line.Contains('\n') || line.Contains('\r')) return false;
        var text = line.Trim();
        return text.StartsWith('#') || Record().IsMatch(text) || Variable().IsMatch(text);
    }

    public static string Build(AdsSettings settings)
    {
        var lines = new List<string>();
        if (settings.AdSensePublisherId is { Length: > 0 } pub)
        {
            var account = pub.StartsWith("ca-", StringComparison.Ordinal) ? pub[3..] : pub;
            lines.Add($"google.com, {account}, DIRECT, {GoogleCertificationId}");
        }
        lines.AddRange(settings.AdsTxtLines.Select(l => l.Trim()));
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var text = new StringBuilder();
        foreach (var line in lines.Where(l => seen.Add(Normalize(l)))) text.Append(line).Append('\n');
        return text.ToString();
    }

    private static string Normalize(string line) => Regex.Replace(line, @"\s*,\s*", ",");

    [GeneratedRegex(@"^[A-Za-z0-9.-]+\.[A-Za-z]{2,}\s*,\s*[^,\s]+\s*,\s*(DIRECT|RESELLER)(\s*,\s*[A-Za-z0-9]+)?\s*(#.*)?$", RegexOptions.IgnoreCase)]
    private static partial Regex Record();

    [GeneratedRegex(@"^(CONTACT|SUBDOMAIN|INVENTORYPARTNERDOMAIN|OWNERDOMAIN|MANAGERDOMAIN)=\S.*$", RegexOptions.IgnoreCase)]
    private static partial Regex Variable();
}
