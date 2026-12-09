using ModularBlazor.Modules.Ads.Server.Core.Settings;

namespace ModularBlazor.Modules.Ads.Server.Core.Stats;

/// <summary>The measurement the floors are chosen from: per tier and bidder, and a suggested floor per tier.</summary>
public sealed record MeasurementReport(int FromDay, int ToDay, IReadOnlyList<BidderRow> Bidders, IReadOnlyList<TierRow> Tiers,
    IReadOnlyList<DealRow>? Deals = null);

/// <summary>A deal's bids (estimated): how many came in, won, and lost in GAM, and the median bid.</summary>
public sealed record DealRow(string Bidder, string DealId, decimal Bids, decimal Won, decimal Lost, decimal MedianBid);

/// <summary>
/// A bidder in a tier: auctions it was asked in (estimated), and what became of its answers. <see cref="LostGoogle"/> and
/// <see cref="LostOther"/> count bids that cleared the floor but lost in GAM to Google's demand or to another line item.
/// </summary>
public sealed record BidderRow(string Tier, string Bidder, decimal Bids, decimal Won, decimal Timeouts, decimal NoBids, decimal BelowFloor,
    decimal MedianBid, decimal LostGoogle = 0, decimal LostOther = 0)
{
    /// <summary>Share of its bids that won, 0–1.</summary>
    public decimal WinRate => Bids == 0 ? 0 : Won / Bids;
}

/// <summary>
/// A tier's winning bids and a floor suggestion. <see cref="SuggestedFloor"/> is the highest CPM at or below the
/// median winning bid that would still keep at least <see cref="Measurement.KeepShare"/> of the winning bids;
/// <see cref="FillLost"/> is the share of winning bids it would drop. Null while there are too few wins.
/// </summary>
public sealed record TierRow(string Tier, decimal Won, decimal MedianWinningBid, decimal CurrentFloor, decimal? SuggestedFloor, decimal? FillLost);

public static class Measurement
{
    /// <summary>A suggestion keeps at least this share of the winning bids.</summary>
    public const decimal KeepShare = 0.9m;

    /// <summary>Fewer estimated wins than this in a tier: no suggestion yet.</summary>
    public const decimal MinWins = 200m;

    public static MeasurementReport Build(AdsSettings settings, IReadOnlyCollection<BidStat> stats, int fromDay, int toDay)
    {
        var bidders = stats.GroupBy(s => (s.Tier, s.Bidder)).OrderBy(g => g.Key.Tier, StringComparer.Ordinal).ThenBy(g => g.Key.Bidder, StringComparer.Ordinal)
            .Select(g =>
            {
                decimal Sum(string outcome) => g.Where(s => s.Outcome == outcome).Sum(s => s.Estimated);
                decimal LostTo(string reason) => g.Where(s => s.Outcome == BidOutcomes.Lost && s.Reason == reason).Sum(s => s.Estimated);
                var bids = g.Where(s => s.Outcome == BidOutcomes.Bid).ToList();
                return new BidderRow(g.Key.Tier, g.Key.Bidder, bids.Sum(s => s.Estimated), Sum(BidOutcomes.Won), Sum(BidOutcomes.Timeout),
                    Sum(BidOutcomes.NoBid), Sum(BidOutcomes.BelowFloor), WeightedMedian(bids.Select(s => (s.CpmBucket, s.Estimated))),
                    LostTo(BidReasons.LostGoogle), LostTo(BidReasons.LostOther));
            }).ToList();

        var tiers = new List<TierRow>();
        foreach (var tier in settings.Tiers)
        {
            var wins = stats.Where(s => s.Tier == tier.Code && s.Outcome == BidOutcomes.Won).Select(s => (s.CpmBucket, s.Estimated)).ToList();
            var total = wins.Sum(w => w.Estimated);
            var current = CurrentFloor(settings, tier.Code);
            if (total < MinWins)
            {
                tiers.Add(new TierRow(tier.Code, total, total == 0 ? 0 : WeightedMedian(wins), current, null, null));
                continue;
            }
            var median = WeightedMedian(wins);
            var (suggested, lost) = Suggest(wins, total, median);
            tiers.Add(new TierRow(tier.Code, total, median, current, suggested, lost));
        }
        var deals = stats.Where(s => s.DealId.Length > 0).GroupBy(s => (s.Bidder, s.DealId))
            .OrderBy(g => g.Key.Bidder, StringComparer.Ordinal).ThenBy(g => g.Key.DealId, StringComparer.Ordinal)
            .Select(g => new DealRow(g.Key.Bidder, g.Key.DealId,
                g.Where(s => s.Outcome == BidOutcomes.Bid).Sum(s => s.Estimated), g.Where(s => s.Outcome == BidOutcomes.Won).Sum(s => s.Estimated),
                g.Where(s => s.Outcome == BidOutcomes.Lost).Sum(s => s.Estimated),
                WeightedMedian(g.Where(s => s.Outcome is BidOutcomes.Bid or BidOutcomes.Won).Select(s => (s.CpmBucket, s.Estimated))))).ToList();
        return new MeasurementReport(fromDay, toDay, bidders, tiers, deals);
    }

    /// <summary>The lowest display floor of the tier (what a bid must clear everywhere), 0 when none.</summary>
    private static decimal CurrentFloor(AdsSettings settings, string tier) =>
        settings.Floors.Where(f => f.Tier == tier && f.Format == FloorFormats.Display).Select(f => f.CpmUsd).DefaultIfEmpty(0m).Min();

    private static (decimal Floor, decimal Lost) Suggest(IReadOnlyList<(decimal Cpm, decimal Weight)> wins, decimal total, decimal median)
    {
        var best = 0m;
        var bestLost = 0m;
        foreach (var candidate in wins.Select(w => w.Cpm).Distinct().Where(c => c <= median).Order())
        {
            var lost = wins.Where(w => w.Cpm < candidate).Sum(w => w.Weight) / total;
            if (1 - lost < KeepShare) break;
            best = candidate;
            bestLost = lost;
        }
        return (best, decimal.Round(bestLost, 4));
    }

    public static decimal WeightedMedian(IEnumerable<(decimal Value, decimal Weight)> values)
    {
        var sorted = values.Where(v => v.Weight > 0).OrderBy(v => v.Value).ToList();
        if (sorted.Count == 0) return 0m;
        var half = sorted.Sum(v => v.Weight) / 2;
        var seen = 0m;
        foreach (var (value, weight) in sorted)
        {
            seen += weight;
            if (seen >= half) return value;
        }
        return sorted[^1].Value;
    }
}
