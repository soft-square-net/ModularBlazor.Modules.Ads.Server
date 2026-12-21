using System.Globalization;
using ModularBlazor.Modules.Ads.Server.Core.Campaigns;
using ModularBlazor.Modules.Ads.Server.Core.Pages;
using ModularBlazor.Modules.Ads.Server.Core.Settings;

namespace ModularBlazor.Modules.Ads.Server.Core.House;

public static class HouseOutcomes
{
    /// <summary>A booked sponsorship fills the slot.</summary>
    public const string Sponsor = "sponsor";

    /// <summary>A CPM campaign fills the slot.</summary>
    public const string House = "house";

    /// <summary>Nothing of ours: the normal GPT and Prebid path.</summary>
    public const string Bid = "bid";
}

/// <summary>A slot the page asks about: its id on the page, its slot type code and, when the page knows it, its size.</summary>
public sealed record HouseSlot(string Code, string Type, int? Width = null, int? Height = null);

/// <summary>What the decision needs to know about the page view. <see cref="Today"/> is the UTC day as <c>yyyyMMdd</c>.</summary>
public sealed record HouseContext(AdsSettings Settings, string? Section, string? Language, bool PostOff, bool Auction, string? Device,
    string? Country, int Today)
{
    /// <summary>The viewer's pricing tier (from the country).</summary>
    public string Tier => Settings.TierOf(Country?.Trim());

    internal string SectionKey => Section is { Length: > 0 } s ? s : PageConfigBuilder.NoSection;

    internal string? Lang => Language is { Length: >= 2 } l ? l[..2].ToLowerInvariant() : null;
}

/// <summary>A campaign that serves today, with its terms, its approved creatives and the views counted so far.</summary>
public sealed record HouseCandidate(Campaign Campaign, CampaignData Data, IReadOnlyList<Creative> Creatives, long ShownTotal)
{
    public static HouseCandidate Of(Campaign campaign, IEnumerable<Creative> creatives, long shownTotal) =>
        new(campaign, campaign.Data(), [.. creatives.Where(c => c.Status == CreativeStatuses.Approved).OrderBy(c => c.Id)], shownTotal);
}

/// <summary>The answer for one slot; <see cref="Creative"/> and <see cref="CampaignId"/> are set unless the outcome is <c>bid</c>.</summary>
/// <summary>A CPM campaign's offer to the auction: its creative, campaign and price in USD per thousand (at most <see cref="HouseDecider.BidDecimals"/> decimals).</summary>
public sealed record HouseBid(Creative Creative, int CampaignId, decimal CpmUsd);

public sealed record HouseDecision(string Outcome, Creative? Creative = null, int? CampaignId = null)
{
    public static readonly HouseDecision Bid = new(HouseOutcomes.Bid);
}

/// <summary>
/// Who fills a slot, in this order: ads off for the post, a slot held by a direct deal, a sponsorship booked today, a
/// CPM campaign where house always wins (the viewer's country is in the list), a CPM campaign when no auction may run
/// (no consent), else the normal auction (<c>bid</c>). Pure, so every rung is unit tested.
/// </summary>
public static class HouseDecider
{
    /// <summary>A viewport this wide or wider is a desktop one (the slot types' size sets start at the same width).</summary>
    public const int DesktopMinWidth = 768;

    public static HouseDecision Decide(HouseContext ctx, HouseSlot slot, IReadOnlyList<HouseCandidate> candidates)
    {
        if (Open(ctx, slot) is not { } type) return HouseDecision.Bid;
        var fits = Fits(ctx, type, candidates);

        foreach (var sponsor in fits.Where(c => c.Data.Pricing == PricingModels.Sponsorship)
                     .OrderByDescending(c => Specificity(ctx, c.Data)).ThenBy(c => c.Campaign.Id))
            if (Creative(ctx, type, slot, sponsor) is { } shown)
                return new HouseDecision(HouseOutcomes.Sponsor, shown, sponsor.Campaign.Id);

        var viaCountry = ctx.Country is { Length: 2 } country
                         && ctx.Settings.HouseAlwaysWinsCountries.Contains(country, StringComparer.OrdinalIgnoreCase);
        if (!viaCountry && ctx.Auction) return HouseDecision.Bid;

        foreach (var (candidate, _, creative) in Ranked(ctx, type, slot, fits))
            return new HouseDecision(HouseOutcomes.House, creative, candidate.Campaign.Id);
        return HouseDecision.Bid;
    }

    /// <summary>The decimals of a bid's price (USD per thousand); the price is cut, never rounded up.</summary>
    public const int BidDecimals = 4;

    /// <summary>
    /// The price a CPM campaign offers the auction for a slot the decision left to it (<see cref="Decide"/> says <c>bid</c>
    /// and an auction may run): the same campaigns, tiers, pacing and creatives as the house outcome, the best one by
    /// USD price, then furthest behind its pacing. Null when none is eligible. The floors are the browser's to apply.
    /// </summary>
    public static HouseBid? BidFor(HouseContext ctx, HouseSlot slot, IReadOnlyList<HouseCandidate> candidates)
    {
        if (!ctx.Auction || Open(ctx, slot) is not { } type) return null;
        if (Decide(ctx, slot, candidates).Outcome != HouseOutcomes.Bid) return null;
        foreach (var (candidate, usd, creative) in Ranked(ctx, type, slot, Fits(ctx, type, candidates)))
        {
            var cpm = decimal.Round(usd, BidDecimals, MidpointRounding.ToZero);
            if (cpm > 0) return new HouseBid(creative, candidate.Campaign.Id, cpm);
        }
        return null;
    }

    /// <summary>The slot type when ads may be filled here at all: ads on, the post not off, a known slot type, no direct deal on it.</summary>
    private static SlotType? Open(HouseContext ctx, HouseSlot slot)
    {
        var settings = ctx.Settings;
        if (!settings.Enabled || ctx.PostOff) return null;
        if (settings.Slots.FirstOrDefault(t => t.Code == slot.Type) is not { } type) return null;
        var today = DayOf(ctx.Today);
        return settings.Prebid.Deals.Any(d => d.Kind == DealKinds.Direct && d.ActiveOn(today) && d.Covers(type.Code, ctx.SectionKey)) ? null : type;
    }

    private static List<HouseCandidate> Fits(HouseContext ctx, SlotType type, IReadOnlyList<HouseCandidate> candidates) =>
        [.. candidates.Where(c => Matches(ctx, type, c.Data) && c.Data.Status == CampaignStatuses.Active
                                  && c.Data.Pricing is PricingModels.Sponsorship or PricingModels.Cpm)];

    /// <summary>The CPM campaigns that may fill the slot now, best first, each with its USD price and the creative it would show.</summary>
    private static IEnumerable<(HouseCandidate Candidate, decimal Usd, Creative Creative)> Ranked(HouseContext ctx, SlotType type, HouseSlot slot,
        List<HouseCandidate> fits)
    {
        var tier = ctx.Tier;
        var ranked = fits.Where(c => c.Data.Pricing == PricingModels.Cpm && !Spent(ctx, c))
            .Select(c => (Candidate: c, Usd: PriceUsd(ctx.Settings, c.Data, tier)))
            .Where(x => x.Usd is not null)
            .OrderByDescending(x => x.Usd).ThenByDescending(x => Deficit(ctx, x.Candidate)).ThenBy(x => x.Candidate.Campaign.Id);
        foreach (var (candidate, usd) in ranked)
            if (Creative(ctx, type, slot, candidate) is { } shown)
                yield return (candidate, usd!.Value, shown);
    }

    /// <summary>Whether the campaign is on today, in this section, language and device, for this slot type and the viewer's tier.</summary>
    public static bool Matches(HouseContext ctx, SlotType type, CampaignData data)
    {
        var t = data.Targeting;
        if (Days.Parse(data.From) is not { } from || Days.Parse(data.To) is not { } to || ctx.Today < from || ctx.Today > to) return false;
        return Allows(t.SlotTypes, type.Code) && Allows(t.Sections, ctx.SectionKey) && Allows(t.Languages, ctx.Lang)
               && Allows(t.Devices, ctx.Device) && Allows(t.Tiers, ctx.Tier);
    }

    /// <summary>An empty list allows everything; otherwise the value must be in it (a missing value is not).</summary>
    private static bool Allows(IReadOnlyList<string> list, string? value) =>
        list.Count == 0 || (value is not null && list.Contains(value, StringComparer.Ordinal));

    /// <summary>More targeted wins: a named section first, then slot type, then the other dimensions.</summary>
    private static int Specificity(HouseContext ctx, CampaignData data)
    {
        var t = data.Targeting;
        return (t.Sections.Count > 0 ? 1000 : 0) + (t.SlotTypes.Count > 0 ? 100 : 0)
               + (t.Tiers.Count > 0 ? 1 : 0) + (t.Languages.Count > 0 ? 1 : 0) + (t.Devices.Count > 0 ? 1 : 0);
    }

    /// <summary>The tier's price in USD (the header-bidding rates); null when the campaign has no price in the tier or no rate.</summary>
    public static decimal? PriceUsd(AdsSettings settings, CampaignData data, string tier)
    {
        if (data.Prices.FirstOrDefault(p => p.Tier == tier) is not { Amount: > 0 } price) return null;
        if (price.Currency == CampaignData.Usd) return price.Amount;
        return settings.Prebid.Rates.FirstOrDefault(r => r.Currency == price.Currency) is { PerUsd: > 0 } rate ? price.Amount / rate.PerUsd : null;
    }

    /// <summary>The views the campaign should have had by the end of today if spread evenly; null without a goal.</summary>
    public static decimal? Target(HouseContext ctx, CampaignData data)
    {
        if (data.ImpressionGoal is not { } goal || Days.Parse(data.From) is not { } from || Days.Parse(data.To) is not { } to) return null;
        var total = Math.Max(1, DayOf(to).DayNumber - DayOf(from).DayNumber + 1);
        var elapsed = Math.Clamp(DayOf(ctx.Today).DayNumber - DayOf(from).DayNumber + 1, 0, total);
        return Math.Ceiling(goal * (decimal)elapsed / total);
    }

    /// <summary>How far behind even pacing the campaign is (views); 0 without a goal.</summary>
    public static decimal Deficit(HouseContext ctx, HouseCandidate c) =>
        Target(ctx, c.Data) is { } target ? target - c.ShownTotal : 0m;

    /// <summary>The goal is met, or (even pacing) today's share of it is.</summary>
    public static bool Spent(HouseContext ctx, HouseCandidate c)
    {
        if (c.Data.ImpressionGoal is not { } goal) return false;
        if (c.ShownTotal >= goal) return true;
        return c.Data.EvenPacing && Target(ctx, c.Data) is { } target && c.ShownTotal >= target;
    }

    /// <summary>The approved creative that suits the slot best, or null when none does.</summary>
    private static Creative? Creative(HouseContext ctx, SlotType type, HouseSlot slot, HouseCandidate candidate) =>
        candidate.Creatives
            .Select(c => (Creative: c, Fit: Fit(ctx, type, slot, c)))
            .Where(x => x.Fit is not null)
            .OrderBy(x => x.Fit!.Value.Rank).ThenBy(x => x.Fit!.Value.Waste).ThenBy(x => x.Creative.Id)
            .Select(x => x.Creative)
            .FirstOrDefault();

    /// <summary>The slot kinds a native creative can fill: they flow with the page and take any shape.</summary>
    public static bool AllowsNative(SlotType type) => type.Kind is SlotKinds.InArticle or SlotKinds.Between;

    /// <summary>
    /// How well a creative suits the slot: rank 0 is the size the page reported, 1 a size of the slot type, 2 smaller
    /// than one (then the unused area). Null when it does not fit. A native creative fits slot types that allow it.
    /// </summary>
    public static (int Rank, int Waste)? Fit(HouseContext ctx, SlotType type, HouseSlot slot, Creative creative)
    {
        if (creative.Kind == CreativeKinds.Native) return AllowsNative(type) ? (0, 0) : null;
        if (creative.Kind != CreativeKinds.Image || creative.Width is not { } w || creative.Height is not { } h) return null;
        if (slot.Width is { } sw && w > sw) return null;
        if (slot.Height is { } sh && h > sh) return null;
        if (slot.Width == w && slot.Height == h) return (0, 0);
        var sizes = SizesFor(type, ctx.Device);
        if (sizes.Any(s => s.Width == w && s.Height == h)) return (1, 0);
        if (SlotKinds.InVideo.Contains(type.Kind)) return null; // a small page banner does not fill a video's break: listed sizes only
        var roomy = sizes.Where(s => w <= s.Width && h <= s.Height).Select(s => s.Width * s.Height - w * h).ToList();
        return roomy.Count > 0 ? (2, roomy.Min()) : null;
    }

    /// <summary>The slot type's sizes for the device: the small breakpoints for mobile, the wide ones for desktop, all when unknown.</summary>
    public static IReadOnlyList<AdSize> SizesFor(SlotType type, string? device)
    {
        var sets = device switch
        {
            FloorDevices.Mobile => type.Sizes.Where(s => s.MinWidth < DesktopMinWidth),
            FloorDevices.Desktop => type.Sizes.Where(s => s.MinWidth >= DesktopMinWidth),
            _ => type.Sizes
        };
        var picked = sets.SelectMany(s => s.Sizes).ToList();
        return picked.Count > 0 ? picked : [.. type.Sizes.SelectMany(s => s.Sizes)];
    }

    private static DateOnly DayOf(int day) => new(day / 10000, day / 100 % 100, day % 100);

    /// <summary>The UTC day as <c>yyyyMMdd</c>.</summary>
    public static int DayNumberOf(DateTimeOffset at) =>
        int.Parse(at.UtcDateTime.ToString("yyyyMMdd", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
}

/// <summary>Campaigns that serve today: active and the day within their days.</summary>
public sealed class ServingCampaignsSpec : Specification<Campaign>
{
    public ServingCampaignsSpec(int today) =>
        Query.AsNoTracking().Where(c => c.Status == CampaignStatuses.Active && c.FromDay <= today && c.ToDay >= today).OrderBy(c => c.Id);
}

/// <summary>Active campaigns that have not ended: the ones whose approved creatives the page config may announce.</summary>
public sealed class LiveCampaignsSpec : Specification<Campaign>
{
    public LiveCampaignsSpec(int today) =>
        Query.AsNoTracking().Where(c => c.Status == CampaignStatuses.Active && c.ToDay >= today);
}

public sealed class ApprovedCreativesOfCampaignsSpec : Specification<Creative>
{
    public ApprovedCreativesOfCampaignsSpec(IReadOnlyCollection<int> campaignIds) =>
        Query.AsNoTracking().Where(c => campaignIds.Contains(c.CampaignId) && c.Status == CreativeStatuses.Approved).OrderBy(c => c.Id);
}
