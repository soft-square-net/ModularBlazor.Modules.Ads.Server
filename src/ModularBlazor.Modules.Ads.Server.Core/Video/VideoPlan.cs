using System.Globalization;
using System.Text.Json.Serialization;
using ModularBlazor.Modules.Ads.Server.Core.Campaigns;
using ModularBlazor.Modules.Ads.Server.Core.House;
using ModularBlazor.Modules.Ads.Server.Core.Pages;
using ModularBlazor.Modules.Ads.Server.Core.Settings;

namespace ModularBlazor.Modules.Ads.Server.Core.Video;

/// <summary>The ad plan MudTail's video player reads (its <c>adPlanSrc</c>); the field names are the player's.</summary>
public sealed record VideoPlan(string Type, int Version, VideoPlanPolicy Policy, IReadOnlyList<VideoPlanBreak> Breaks)
{
    public const string PlanType = "mudtail-ad-plan";
    public const int PlanVersion = 1;
}

/// <summary><see cref="SkipAfter"/> null means not skippable, and is always written: the player takes a missing one as 5.</summary>
public sealed record VideoPlanPolicy(int MinGap, [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] int? SkipAfter, int MaxNonSkippable);

/// <summary>A break and its ads. <see cref="Filled"/> says who fills it: <c>sponsor</c>, <c>house</c> or <c>auction</c> (Google).</summary>
public sealed record VideoPlanBreak(string Id, string Offset, string Kind,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Duration, string Filled, IReadOnlyList<VideoPlanAd> Ads);

/// <summary>
/// One ad: <c>image</c> (ours) or <c>ima</c> (Google's tag). A <see cref="FallbackOnly"/> ad plays only when the ad before
/// it could not: no consent, nothing sold, or a blocked or slow network.
/// </summary>
public sealed record VideoPlanAd(string Id, string Type,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TagUrl = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Src = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Alt = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Duration = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ClickUrl = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Label = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? FallbackOnly = null);

/// <summary>
/// Builds a video's ad plan: the section's rule places the breaks, and each break is filled like a slot of the page
/// (<see cref="HouseDecider"/>): a sponsorship, a CPM campaign where house always wins, else Google with the best CPM
/// campaign behind it. A break nobody can fill is left out. Pure, so the rules are unit tested.
/// </summary>
public static class VideoPlanBuilder
{
    /// <summary>The break is filled by Google (and our own ad behind it).</summary>
    public const string Auction = "auction";

    public const string GoogleAdId = "google";

    private const string DefaultLanguage = "ar"; // as the page config

    /// <summary>The plan, or null when the video has no ads.</summary>
    /// <param name="ctx">The view; whether an auction may run is not asked, the player checks consent itself.</param>
    /// <param name="candidates">The campaigns that serve today.</param>
    /// <param name="seconds">The video's length; null when unknown or live.</param>
    /// <param name="post">The post's public id, for the targeting.</param>
    /// <param name="pageUrl">The page's public https address, which Google wants with the request; null to leave it out.</param>
    public static VideoPlan? Build(HouseContext ctx, IReadOnlyList<HouseCandidate> candidates, double? seconds, string? post = null, string? pageUrl = null)
    {
        var settings = ctx.Settings;
        var video = settings.Video;
        if (!settings.Enabled || !video.Enabled || ctx.PostOff || settings.RuleFor(ctx.Section) is { Off: true }) return null;
        if (video.RuleFor(ctx.Section, seconds) is not { Off: false } rule) return null;

        var breaks = new List<VideoPlanBreak>();
        var used = new HashSet<int>(); // the CPM campaigns this plan already shows
        var (mids, overlays) = (0, 0);
        foreach (var brk in rule.Breaks)
        {
            if (settings.Slots.FirstOrDefault(t => t.Code == brk.Slot) is not { } type || !SlotKinds.InVideo.Contains(type.Kind)) continue;
            var overlay = type.Kind == SlotKinds.VideoOverlay;
            var stays = overlay ? brk.Seconds : video.ImageSeconds;
            // The player draws overlays itself, so Google's ads play only in the breaks that stop the video.
            var google = video.Google && !overlay && settings.GamNetworkCode is { Length: > 0 };

            var own = Decide(ctx with { Auction = google }, type, candidates, used);
            var filled = own.Outcome;
            var ads = new List<VideoPlanAd>();
            if (own.Creative is null && google)
            {
                filled = Auction;
                ads.Add(new VideoPlanAd(GoogleAdId, "ima", TagUrl: GoogleTag(ctx, type, brk.At, post, pageUrl)));
                own = Decide(ctx with { Auction = false }, type, candidates, used);
            }
            if (own.Creative is { } creative)
                ads.Add(Picture(ctx, type, creative, stays) with { FallbackOnly = filled == Auction ? true : null });
            if (ads.Count == 0) continue;
            if (own.Outcome == HouseOutcomes.House) used.Add(own.CampaignId!.Value);

            var id = overlay ? $"overlay-{++overlays}" : brk.At switch { VideoBreak.Start => "pre", VideoBreak.End => "post", _ => $"mid-{++mids}" };
            if (breaks.Any(b => b.Id == id)) id = $"{id}-{type.Code}"; // two slot types at the start or the end
            breaks.Add(new VideoPlanBreak(id, brk.At, overlay ? "overlay" : "linear", overlay ? brk.Seconds : null, filled, ads));
        }
        if (breaks.Count == 0) return null;
        var policy = video.Policy;
        return new VideoPlan(VideoPlan.PlanType, VideoPlan.PlanVersion,
            new VideoPlanPolicy(policy.MinGap, policy.Skippable ? policy.SkipAfter : null, policy.MaxNonSkippable), breaks);
    }

    /// <summary>
    /// The page's decision, but a CPM campaign the plan does not show yet goes first, so a video with three breaks does not
    /// repeat one ad when there are others. A sponsorship keeps every break it booked.
    /// </summary>
    private static HouseDecision Decide(HouseContext ctx, SlotType type, IReadOnlyList<HouseCandidate> candidates, HashSet<int> used)
    {
        var slot = new HouseSlot(type.Code, type.Code);
        var best = HouseDecider.Decide(ctx, slot, candidates);
        if (best.Outcome != HouseOutcomes.House || !used.Contains(best.CampaignId!.Value)) return best;
        var other = HouseDecider.Decide(ctx, slot, [.. candidates.Where(c => !used.Contains(c.Campaign.Id))]);
        return other.Outcome == HouseOutcomes.House ? other : best;
    }

    private static VideoPlanAd Picture(HouseContext ctx, SlotType type, Creative c, int seconds) =>
        new(VideoAdId.Of(type.Code, c.Id), "image", Src: HouseConfig.PictureOf(c), Alt: c.Alt, Duration: seconds, ClickUrl: c.ClickUrl,
            Label: ctx.Settings.Labels.GetValueOrDefault(ctx.Lang ?? DefaultLanguage));

    /// <summary>
    /// Ad Manager's VAST tag for the slot type's ad unit, with the page config's targeting. The player fills in
    /// <c>[CACHEBUSTING]</c>, so every request has a number of its own.
    /// </summary>
    public static string GoogleTag(HouseContext ctx, SlotType type, string at, string? post = null, string? pageUrl = null)
    {
        var unit = $"/{ctx.Settings.GamNetworkCode}/{type.AdUnit.Replace("{section}", ctx.SectionKey, StringComparison.Ordinal)}";
        var sizes = string.Join('|', HouseDecider.SizesFor(type, ctx.Device).Select(s => s.ToString()).Distinct());
        var targeting = $"section={Uri.EscapeDataString(ctx.SectionKey)}&lang={Uri.EscapeDataString(ctx.Lang ?? DefaultLanguage)}";
        if (post is { Length: > 0 }) targeting += $"&post={Uri.EscapeDataString(post)}";
        var position = at switch { VideoBreak.Start => "preroll", VideoBreak.End => "postroll", _ => "midroll" };
        var tag = $"https://pubads.g.doubleclick.net/gampad/ads?iu={Uri.EscapeDataString(unit)}&sz={Uri.EscapeDataString(sizes)}"
            + $"&env=vp&gdfp_req=1&output=vast&unviewed_position_start=1&vpos={position}&cust_params={Uri.EscapeDataString(targeting)}";
        if (pageUrl is not null) tag += $"&description_url={Uri.EscapeDataString(pageUrl)}";
        return tag + "&correlator=[CACHEBUSTING]";
    }
}

/// <summary>The id our ads carry in a plan, <c>{slot type}:{creative}</c>: what the player reports back is enough to count it.</summary>
public static class VideoAdId
{
    public static string Of(string slot, int creative) => string.Create(CultureInfo.InvariantCulture, $"{slot}:{creative}");

    public static bool TryParse(string? id, out string slot, out int creative)
    {
        (slot, creative) = ("", 0);
        if (id is not { Length: > 0 and <= 60 }) return false;
        var at = id.IndexOf(':');
        if (at < 1) return false;
        slot = id[..at];
        return int.TryParse(id.AsSpan(at + 1), NumberStyles.None, CultureInfo.InvariantCulture, out creative) && creative > 0;
    }
}
