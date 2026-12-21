using System.Globalization;
using System.Text;
using ModularBlazor.Modules.Ads.Server.Core.Campaigns;
using ModularBlazor.Modules.Ads.Server.Core.Settings;

namespace ModularBlazor.Modules.Ads.Server.Core.House;

/// <summary>
/// One row of a campaign report: a day and a creative, summed over country tiers and slots. <see cref="Ctr"/> is clicks
/// divided by views (0.0125 is 1.25 %, four decimals); <see cref="DeliveredValueUsd"/> is (views plus auctions won) times the
/// campaign's CPM in USD divided by a thousand, each at its own country tier's price (0 for a sponsorship). A house ad delivered
/// through Ad Manager is drawn inside Google's frame, so the page cannot count a view for it; its win stands for the view.
/// </summary>
public sealed record ReportRow(string Day, int CreativeId, long Shown, long Clicks, decimal Ctr, long Won, long Lost, decimal DeliveredValueUsd);

public sealed record ReportTotals(long Shown, long Clicks, decimal Ctr, long Won, long Lost, decimal DeliveredValueUsd);

/// <summary>
/// The campaign's goal against its views so far (all days, not only the report's range). <see cref="Pacing"/> is
/// <c>none</c> (no goal), <c>met</c>, <c>behind</c> (fewer views than even spreading would have by today's end) or <c>on-track</c>.
/// <see cref="FlatPriceUsd"/> is a sponsorship's booked price in USD (null when it has no rate, or for a CPM campaign).
/// </summary>
public sealed record ReportGoal(string Pricing, long? ImpressionGoal, bool EvenPacing, long ShownTotal, decimal? TargetToDate, long? Remaining,
    string Pacing, decimal? FlatPriceUsd);

public sealed record CampaignReport(int CampaignId, string Name, string Pricing, string From, string To, string Currency,
    IReadOnlyList<ReportRow> Rows, ReportTotals Totals, ReportGoal Goal);

public static class HouseReports
{
    public const int DefaultDays = 30;
    public const int MaxDays = 366;

    /// <summary>
    /// The days asked for: both missing is the last <see cref="DefaultDays"/> days up to today (UTC); only one given is
    /// completed from the other. Null with the reason when a day is malformed, the range is backwards or longer than <see cref="MaxDays"/>.
    /// </summary>
    public static (int From, int To)? Range(string? from, string? to, int today, out string? error)
    {
        error = null;
        int? f = null, t = null;
        if (!string.IsNullOrWhiteSpace(from) && (f = Days.Parse(from.Trim())) is null) error = "Give 'from' as yyyy-MM-dd.";
        if (!string.IsNullOrWhiteSpace(to) && (t = Days.Parse(to.Trim())) is null) error = "Give 'to' as yyyy-MM-dd.";
        if (error is not null) return null;
        var last = t ?? (f is { } start && start > today ? start : today);
        var first = f ?? ToDay(DayOf(last).AddDays(1 - DefaultDays));
        if (last < first) { error = "'from' is after 'to'."; return null; }
        if (DayOf(last).DayNumber - DayOf(first).DayNumber + 1 > MaxDays) { error = $"At most {MaxDays} days."; return null; }
        return (first, last);
    }

    /// <summary>The report: the counters summed per day and creative, the value at each row's tier price, the totals and the goal.</summary>
    public static CampaignReport Build(Campaign campaign, AdsSettings settings, IReadOnlyList<HouseStat> inRange, long shownTotal, int today, int from, int to)
    {
        var data = campaign.Data();
        var cpm = data.Pricing == PricingModels.Cpm;
        var rows = inRange.Where(s => s.Day >= from && s.Day <= to)
            .GroupBy(s => (s.Day, s.CreativeId))
            .OrderBy(g => g.Key.Day).ThenBy(g => g.Key.CreativeId)
            .Select(g =>
            {
                var shown = g.Sum(s => s.Shown);
                var clicks = g.Sum(s => s.Clicks);
                var value = cpm ? g.Sum(s => (s.Shown + s.Won) * (HouseDecider.PriceUsd(settings, data, s.Tier) ?? 0m) / 1000m) : 0m;
                return new ReportRow(Days.Write(g.Key.Day), g.Key.CreativeId, shown, clicks, Ratio(clicks, shown), g.Sum(s => s.Won), g.Sum(s => s.Lost),
                    decimal.Round(value, 4));
            }).ToList();
        var shownSum = rows.Sum(r => r.Shown);
        var clickSum = rows.Sum(r => r.Clicks);
        var totals = new ReportTotals(shownSum, clickSum, Ratio(clickSum, shownSum), rows.Sum(r => r.Won), rows.Sum(r => r.Lost), rows.Sum(r => r.DeliveredValueUsd));
        return new CampaignReport(campaign.Id, data.Name, data.Pricing, Days.Write(from), Days.Write(to), CampaignData.Usd, rows, totals,
            Goal(settings, data, shownTotal, today));
    }

    private static ReportGoal Goal(AdsSettings settings, CampaignData data, long shownTotal, int today)
    {
        var target = HouseDecider.Target(new HouseContext(settings, null, null, false, false, null, null, today), data);
        var pacing = data.ImpressionGoal is not { } goal ? "none"
            : shownTotal >= goal ? "met"
            : target is { } t && shownTotal < t ? "behind" : "on-track";
        decimal? flat = null;
        if (data.Pricing == PricingModels.Sponsorship && data.FlatPrice is { } price && data.FlatCurrency is { } currency)
            flat = currency == CampaignData.Usd ? price
                : settings.Prebid.Rates.FirstOrDefault(r => r.Currency == currency) is { PerUsd: > 0 } rate ? decimal.Round(price / rate.PerUsd, 4) : null;
        return new ReportGoal(data.Pricing, data.ImpressionGoal, data.EvenPacing, shownTotal, target,
            data.ImpressionGoal is { } g ? Math.Max(0, g - shownTotal) : null, pacing, flat);
    }

    private static decimal Ratio(long part, long whole) => whole <= 0 ? 0m : decimal.Round((decimal)part / whole, 4);

    private static DateOnly DayOf(int day) => new(day / 10000, day / 100 % 100, day % 100);

    private static int ToDay(DateOnly d) => d.Year * 10000 + d.Month * 100 + d.Day;

    /// <summary>The report as CSV (RFC 4180, CRLF): a header, a row per day and creative, then a <c>total</c> row.</summary>
    public static string Csv(CampaignReport report)
    {
        var text = new StringBuilder();
        text.Append("day,creative,shown,clicks,ctr,won,lost,delivered_value_usd\r\n");
        foreach (var r in report.Rows)
            Line(text, r.Day, r.CreativeId.ToString(CultureInfo.InvariantCulture), Num(r.Shown), Num(r.Clicks), Dec(r.Ctr), Num(r.Won), Num(r.Lost), Dec(r.DeliveredValueUsd));
        var t = report.Totals;
        Line(text, "total", "", Num(t.Shown), Num(t.Clicks), Dec(t.Ctr), Num(t.Won), Num(t.Lost), Dec(t.DeliveredValueUsd));
        return text.ToString();

        static string Num(long n) => n.ToString(CultureInfo.InvariantCulture);
        static string Dec(decimal d) => d.ToString("0.####", CultureInfo.InvariantCulture);
    }

    private static void Line(StringBuilder text, params string[] cells) =>
        text.Append(string.Join(',', cells.Select(Cell))).Append("\r\n");

    /// <summary>
    /// One CSV cell. A cell a spreadsheet would read as a formula (it starts with <c>=</c>, <c>+</c>, <c>-</c> or <c>@</c>, or
    /// with a tab or a carriage return) gets a single quote in front; a cell with a comma, a quote or a line break is
    /// quoted with its quotes doubled.
    /// </summary>
    public static string Cell(string? value)
    {
        var cell = value ?? "";
        if (cell.Length > 0 && cell[0] is '=' or '+' or '-' or '@' or '\t' or '\r') cell = "'" + cell;
        return cell.AsSpan().IndexOfAny(",\"\r\n") >= 0 ? "\"" + cell.Replace("\"", "\"\"") + "\"" : cell;
    }
}
