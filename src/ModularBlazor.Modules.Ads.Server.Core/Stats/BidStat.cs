using System.Globalization;
using ModularBlazor.Modules.Ads.Server.Core.Settings;

namespace ModularBlazor.Modules.Ads.Server.Core.Stats;

/// <summary>What happened to a bidder's answer in the browser's auction.</summary>
public static class BidOutcomes
{
    /// <summary>A bid came in (its CPM bucket says how high).</summary>
    public const string Bid = "bid";

    /// <summary>The bid won Prebid's auction and went to GAM as key-values.</summary>
    public const string Won = "won";

    /// <summary>The bidder did not answer in time.</summary>
    public const string Timeout = "timeout";

    /// <summary>The bidder answered without a bid.</summary>
    public const string NoBid = "nobid";

    /// <summary>A bid below the floor was dropped.</summary>
    public const string BelowFloor = "belowfloor";

    /// <summary>A bid cleared the floor but did not win in GAM (the reason says to whom it lost).</summary>
    public const string Lost = "lost";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { Bid, Won, Timeout, NoBid, BelowFloor, Lost };

    /// <summary>Outcomes that carry a CPM.</summary>
    public static bool HasCpm(string outcome) => outcome is Bid or Won or BelowFloor or Lost;
}

/// <summary>Why a bid did not win; coarse on purpose (no advertiser, creative or line item).</summary>
public static class BidReasons
{
    public const string Floor = "floor";
    public const string Timeout = "timeout";

    /// <summary>GAM showed Google's own demand (AdSense or AdX backfill) instead.</summary>
    public const string LostGoogle = "lost-google";

    /// <summary>GAM showed another line item (a direct campaign, a house ad).</summary>
    public const string LostOther = "lost-other";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { Floor, Timeout, LostGoogle, LostOther };
}

/// <summary>
/// One counter of the bid statistics, per day, tier, bidder, slot type, size, outcome and CPM bucket: the data the
/// floors are chosen from (measure first). Aggregated on write, so a busy site writes a few rows, not one per auction.
/// <see cref="Events"/> counts the summaries received; <see cref="Estimated"/> scales them up by the sample rate.
/// </summary>
public sealed class BidStat : AggregateRoot<int>, ITenantOwned
{
    private BidStat() { } // EF Core

    public BidStat(BidStatKey key)
    {
        Day = key.Day;
        Tier = key.Tier;
        Bidder = key.Bidder;
        SlotType = key.SlotType;
        Size = key.Size;
        Outcome = key.Outcome;
        CpmBucket = key.CpmBucket;
        Reason = key.Reason;
        DealId = key.DealId;
    }

    public string TenantId { get; set; } = "";

    /// <summary>The UTC day as <c>yyyyMMdd</c>.</summary>
    public int Day { get; private set; }

    public string Tier { get; private set; } = "";
    public string Bidder { get; private set; } = "";
    public string SlotType { get; private set; } = "";
    public string Size { get; private set; } = "";
    public string Outcome { get; private set; } = "";

    /// <summary>The bid's CPM in USD, rounded down to its price bucket's step; 0 for outcomes without a CPM.</summary>
    public decimal CpmBucket { get; private set; }

    /// <summary>Why the bid did not win (<see cref="BidReasons"/>), empty when not given.</summary>
    public string Reason { get; private set; } = "";

    /// <summary>The PMP deal the bid belongs to, empty for open-auction bids.</summary>
    public string DealId { get; private set; } = "";

    public long Events { get; private set; }
    public decimal Estimated { get; private set; }

    public void Add(long events, decimal estimated)
    {
        Events += events;
        Estimated += estimated;
    }

    public BidStatKey Key => new(Day, Tier, Bidder, SlotType, Size, Outcome, CpmBucket, Reason, DealId);
}

public readonly record struct BidStatKey(int Day, string Tier, string Bidder, string SlotType, string Size, string Outcome, decimal CpmBucket, string Reason = "",
    string DealId = "")
{
    public static int DayOf(DateTimeOffset at) => int.Parse(at.UtcDateTime.ToString("yyyyMMdd", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
}

/// <summary>One auction result the browser reports: bidder, slot type, size, outcome, the CPM when there is one, and optionally why it lost and its deal.</summary>
public sealed record BidEvent(string Bidder, string SlotType, string Size, string Outcome, decimal? Cpm, string? Reason = null,
    string? DealId = null);

/// <summary>A batch of events from one page view, with the share (percent) of page views that report.</summary>
public sealed record BidReport(int SamplePercent, IReadOnlyList<BidEvent> Events);

/// <summary>Turns a browser's report into counters; refuses what the settings do not know (so junk cannot make rows).</summary>
public static class BidStatBuilder
{
    public const int MaxEvents = 40;

    /// <summary>The counters to add: key → (events, estimated page views). Unknown bidders, slot types and sizes are skipped.</summary>
    public static (IReadOnlyDictionary<BidStatKey, (long Events, decimal Estimated)> Counters, int Skipped, string? Problem)
        Build(AdsSettings settings, BidReport report, string tier, DateTimeOffset now)
    {
        var counters = new Dictionary<BidStatKey, (long, decimal)>();
        if (report.Events.Count > MaxEvents) return (counters, 0, $"At most {MaxEvents} events per report.");
        if (report.SamplePercent is < 1 or > 100) return (counters, 0, "The sample is 1–100 %.");
        var weight = 100m / report.SamplePercent;
        var bidders = settings.Prebid.Bidders.Select(b => b.Code).ToHashSet(StringComparer.Ordinal);
        var slots = settings.Slots.Select(s => s.Code).ToHashSet(StringComparer.Ordinal);
        var day = BidStatKey.DayOf(now);
        var skipped = 0;
        foreach (var e in report.Events)
        {
            if (!bidders.Contains(e.Bidder) || !slots.Contains(e.SlotType) || !BidOutcomes.All.Contains(e.Outcome) || !Patterns.Size().IsMatch(e.Size))
            {
                skipped++;
                continue;
            }
            if (e.Reason is { Length: > 0 } reason && !BidReasons.All.Contains(reason)
                || e.DealId is { Length: > 0 } deal && !Patterns.DealId().IsMatch(deal))
            {
                skipped++;
                continue;
            }
            var cpm = 0m;
            if (BidOutcomes.HasCpm(e.Outcome))
            {
                if (e.Cpm is not { } value || value < 0 || value > FloorRule.MaxCpm) { skipped++; continue; }
                cpm = Bucket(settings.Prebid, value);
            }
            var key = new BidStatKey(day, tier, e.Bidder, e.SlotType, e.Size, e.Outcome, cpm, e.Reason ?? "", e.DealId ?? "");
            counters[key] = counters.TryGetValue(key, out var have) ? (have.Item1 + 1, have.Item2 + weight) : (1, weight);
        }
        return (counters.ToDictionary(c => c.Key, c => (c.Value.Item1, c.Value.Item2)), skipped, null);
    }

    /// <summary>The CPM rounded down to the step of its price bucket (what Prebid's <c>hb_pb</c> would say).</summary>
    public static decimal Bucket(PrebidSettings prebid, decimal cpm)
    {
        if (cpm <= 0 || prebid.Buckets.Count == 0) return 0m;
        var step = prebid.StepFor(cpm);
        return Math.Floor(cpm / step) * step;
    }
}

public sealed class BidStatsSinceSpec : Specification<BidStat>
{
    public BidStatsSinceSpec(int fromDay) => Query.AsNoTracking().Where(s => s.Day >= fromDay);
}

public sealed class BidStatByKeySpec : SingleResultSpecification<BidStat>
{
    public BidStatByKeySpec(BidStatKey k) =>
        Query.Where(s => s.Day == k.Day && s.Tier == k.Tier && s.Bidder == k.Bidder && s.SlotType == k.SlotType
                         && s.Size == k.Size && s.Outcome == k.Outcome && s.CpmBucket == k.CpmBucket && s.Reason == k.Reason && s.DealId == k.DealId);
}
