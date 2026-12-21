using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using ModularBlazor.Modules.Ads.Server.Core.Settings;

namespace ModularBlazor.Modules.Ads.Server.Core.Pages;

/// <summary>
/// What a public page needs to show ads (the contract with Module.Site and MudTail's ads plugin, README "Page
/// config"): the GAM network, the consent tool, the label, page targeting and the slots.
/// </summary>
public sealed record PageConfig(
    bool Enabled,
    GptConfig Gpt,
    CmpConfig Cmp,
    IReadOnlyDictionary<string, string> Label,
    IReadOnlyDictionary<string, string> Targeting,
    IReadOnlyList<SlotConfig> Slots,
    PrebidConfig? Prebid = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<PlacedRejection>? Rejected = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] HouseConfig? House = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RefreshConfig? Refresh = null);

/// <summary>
/// Ad refresh (G3d): present only when refresh is on and at least one slot on the page carries <c>refresh: true</c>.
/// The browser refreshes only the slots that carry the flag, at most <see cref="Max"/> times each, <see cref="Seconds"/> apart.
/// </summary>
public sealed record RefreshConfig(int Seconds, int Max);

/// <summary>
/// House ads (G3b), present when ads are on and an approved creative exists: the page asks <see cref="Url"/> which slots
/// our own ads fill and reports shown and click events to <see cref="EventsUrl"/>. Both are on the site's own origin
/// (Site forwards them to the Ads Server).
/// </summary>
public sealed record HouseConfig(string Url, string EventsUrl)
{
    public const string UrlPath = "/_ads/house";
    public const string EventsPath = "/_ads/house-events";

    /// <summary>A creative's picture is at this address plus its id, on the site's own origin.</summary>
    public const string MediaPrefix = "/_ads/media/";

    public static HouseConfig Default { get; } = new(UrlPath, EventsPath);

    /// <summary>
    /// A creative's picture as a page loads it: one kept in Storage goes through the site (<c>/_ads/media/{id}</c>); one the
    /// advertiser hosts on https is used as it is (the site never follows a redirect to another host).
    /// </summary>
    public static string PictureOf(Campaigns.Creative c) => Campaigns.AdAddresses.IsHttps(c.ImageUrl) ? c.ImageUrl : $"{MediaPrefix}{c.Id}";
}

/// <summary>A slot a design asked for (<c>placed=code@place~after</c>): the slot type code, the marker id, and for in-article the paragraph.</summary>
public sealed record PlacedSlot(string Code, string Place, int? After = null)
{
    public const int MaxValues = 12;
    public const int MaxAfter = 50;

    private static readonly Regex Part = new("^[A-Za-z0-9_-]{1,40}$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    /// <summary>Parses every <c>placed</c> value of a request: at most <see cref="MaxValues"/>, each well formed.</summary>
    public static (IReadOnlyList<PlacedSlot> Slots, string? Error) ParseAll(IReadOnlyList<string>? values)
    {
        if (values is not { Count: > 0 }) return ([], null);
        if (values.Count > MaxValues) return ([], $"At most {MaxValues} placed values.");
        var slots = new List<PlacedSlot>(values.Count);
        foreach (var value in values)
        {
            if (!TryParse(value, out var slot))
                return ([], $"'placed' is code@place with an optional ~after (1-{MaxAfter}); letters, digits, - and _ only.");
            slots.Add(slot);
        }
        return (slots, null);
    }

    /// <summary>Parses one <c>placed</c> value: <c>{code}@{place}</c> with an optional <c>~{after}</c> (1–50).</summary>
    public static bool TryParse(string? value, out PlacedSlot slot)
    {
        slot = null!;
        if (value is not { Length: > 0 and <= 100 }) return false;
        var at = value.IndexOf('@');
        if (at < 1) return false;
        var rest = value[(at + 1)..];
        int? after = null;
        var tilde = rest.IndexOf('~');
        if (tilde >= 0)
        {
            if (!int.TryParse(rest[(tilde + 1)..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n)
                || n is < 1 or > MaxAfter) return false;
            after = n;
            rest = rest[..tilde];
        }
        var code = value[..at];
        if (!Part.IsMatch(code) || !Part.IsMatch(rest)) return false;
        slot = new PlacedSlot(code, rest, after);
        return true;
    }
}

/// <summary>A placed slot the page does not show, and why (<see cref="PlacedReasons"/>).</summary>
public sealed record PlacedRejection(string Place, string Reason);

public static class PlacedReasons
{
    /// <summary>The code is not a slot type, or the type is not placeable.</summary>
    public const string UnknownSlot = "unknown-slot";

    /// <summary>More than the policy's placed slots per page.</summary>
    public const string Limit = "limit";

    /// <summary>The same marker id twice (the first one is kept), or an id a rule slot already uses.</summary>
    public const string Duplicate = "duplicate";

    /// <summary>A kind a page has once (top banner, anchor, rail) asked for again.</summary>
    public const string KindLimit = "kind-limit";

    /// <summary>More in-article slots than the section rule's in-article maximum.</summary>
    public const string InArticleMax = "in-article-max";
}

/// <summary>
/// Header bidding for the page (G2), present only when it is on. URLs starting with <c>/</c> are on the site's own
/// origin (Site forwards them to the Ads Server); <see cref="PbsUrl"/> is our Prebid Server.
/// </summary>
public sealed record PrebidConfig(
    bool Enabled,
    int TimeoutMs,
    int PbsTimeoutMs,
    int FailsafeMs,
    string? PbsUrl,
    string AccountId,
    string Currency,
    PriceGranularity PriceGranularity,
    FloorsConfig Floors,
    IReadOnlyList<BidderConfig> Bidders,
    AnalyticsConfig Analytics,
    JsonObject? Ortb2 = null,
    DealsConfig? Deals = null,
    IReadOnlyList<UserIdConfig>? UserIds = null);

/// <summary>The SSP deals running on this page, and whether floors apply to them (H2).</summary>
public sealed record DealsConfig(bool EnforceFloor, IReadOnlyList<DealConfig> Items);

/// <summary>A user ID module to run for this viewer once consent allows (H3); the parameters are public.</summary>
public sealed record UserIdConfig(string Name, IReadOnlyDictionary<string, string> Params);

/// <summary>
/// A running SSP deal. <see cref="Send"/>: a server bidder that wants its deals in the request
/// (<see cref="Settings.Bidder.SendDeals"/>), so the browser puts this deal on that bidder's <c>imp.pmp</c>; absent otherwise.
/// </summary>
public sealed record DealConfig(string Bidder, string DealId, IReadOnlyList<string> SlotTypes,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Send = null);

public sealed record PriceGranularity(IReadOnlyList<PriceBucket> Buckets);

/// <summary>Where the Prebid Floors module and the currency module read their data.</summary>
public sealed record FloorsConfig(string Url, string CurrencyUrl);

/// <summary>A bidder for the browser's auction; <see cref="Params"/> are per slot type code, each already a JSON object.</summary>
public sealed record BidderConfig(string Code, string Mode, IReadOnlyDictionary<string, JsonElement> Params);

public sealed record AnalyticsConfig(string Url, int Sample);

public sealed record GptConfig(string NetworkCode, LazyLoad Lazy);

public sealed record CmpConfig(string Kind, string? PublisherId);

/// <summary>One slot on the page. <see cref="After"/>: in-article slots, after this many paragraphs.</summary>
public sealed record SlotConfig(
    string Id,
    string Type,
    string AdUnit,
    IReadOnlyList<SlotSizes> Sizes,
    Reserve Reserve,
    int? After = null,
    bool? Closable = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Placed = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Refresh = null);

/// <summary>Sizes from a viewport width up, each <c>[width, height]</c>.</summary>
public sealed record SlotSizes(int MinWidth, IReadOnlyList<int[]> Sizes);

/// <summary>Why a page has no ads.</summary>
public enum NoAdsReason { Off, NotConfigured, SectionOff, PostOff, NoSlots }

/// <summary>Builds a page's config from the settings; pure, so the rules are unit tested.</summary>
public static partial class PageConfigBuilder
{
    /// <summary>The section key used in ad unit paths when the page has no section.</summary>
    public const string NoSection = "general";

    public static (PageConfig? Config, NoAdsReason? Reason) Build(AdsSettings settings, string? postPublicId, string? section,
        string? language, bool postOff, IReadOnlyList<PlacedSlot>? placed = null, IReadOnlyList<string>? tags = null, DateOnly? today = null, bool house = false)
    {
        placed = placed is { Count: > 0 } ? placed : null; // an empty list is a page without a design's slots
        if (!settings.Enabled) return (null, NoAdsReason.Off);
        if (settings.GamNetworkCode is not { Length: > 0 } network) return (null, NoAdsReason.NotConfigured);
        if (postOff) return (null, NoAdsReason.PostOff);
        var rule = settings.RuleFor(section);
        if (rule is null || rule.Off) return (null, NoAdsReason.SectionOff);

        var sectionKey = section is { Length: > 0 } s && SafeSegment().IsMatch(s) ? s : NoSection;
        var lang = language is { Length: >= 2 } l ? l[..2].ToLowerInvariant() : "ar";
        var (placedSlots, rejected) = PlaceSlots(settings, rule, placed, network, sectionKey, today ?? DateOnly.FromDateTime(DateTime.UtcNow));
        var overridden = placedSlots.Select(p => p.Type).ToHashSet(StringComparer.Ordinal);
        var slots = new List<SlotConfig>();
        var day = today ?? DateOnly.FromDateTime(DateTime.UtcNow);
        foreach (var code in rule.Slots)
        {
            if (settings.Slots.FirstOrDefault(t => t.Code == code) is not { } type) continue;
            if (SlotKinds.InVideo.Contains(type.Kind)) continue; // the video's own ad plan has these
            if (SlotKinds.PlacedOnly.Contains(type.Kind)) continue; // rail and between: a design places them, a rule cannot
            if (overridden.Contains(type.Kind)) continue; // the design placed this kind, so it wins over the rule
            var unit = $"/{network}/{type.AdUnit.Replace("{section}", sectionKey, StringComparison.Ordinal)}";
            var sizes = SizesOf(type);
            var refresh = Refreshes(settings, type.Code, sectionKey, day);
            switch (type.Kind)
            {
                case SlotKinds.InArticle:
                    for (var i = 1; i <= rule.InArticleMax; i++)
                        slots.Add(new SlotConfig($"{type.Code}-{i}", type.Kind, unit, sizes, type.Reserve, After: rule.InArticleEvery * i, Refresh: refresh));
                    break;
                case SlotKinds.MobileAnchor:
                    slots.Add(new SlotConfig(type.Code, type.Kind, unit, sizes, type.Reserve, Closable: true, Refresh: refresh));
                    break;
                default:
                    slots.Add(new SlotConfig(type.Code, type.Kind, unit, sizes, type.Reserve, Refresh: refresh));
                    break;
            }
        }
        // A placed marker id that a rule slot uses already is dropped: one id is one slot on the page.
        var taken = slots.Select(sl => sl.Id).ToHashSet(StringComparer.Ordinal);
        var collisions = placedSlots.Where(p => taken.Contains(p.Slot.Id)).ToList();
        if (collisions.Count > 0)
        {
            placedSlots = placedSlots.Except(collisions).ToList();
            rejected.AddRange(collisions.Select(c => new PlacedRejection(c.Slot.Id, PlacedReasons.Duplicate)));
        }
        slots.AddRange(placedSlots.Select(p => p.Slot));
        if (slots.Count == 0) return (null, NoAdsReason.NoSlots);

        var targeting = new Dictionary<string, string> { ["section"] = sectionKey, ["lang"] = lang };
        if (postPublicId is { Length: > 0 } post && SafeSegment().IsMatch(post)) targeting["post"] = post;
        var cmp = new CmpConfig(settings.Cmp, settings.Cmp == CmpKinds.Google ? settings.AdSensePublisherId : null);
        var inVideo = settings.Slots.Where(t => SlotKinds.InVideo.Contains(t.Kind)).Select(t => t.Code).ToHashSet(StringComparer.Ordinal);
        IReadOnlyList<string> pageCodes = [.. rule.Slots.Where(c => !inVideo.Contains(c))];
        var prebidCodes = placed is null
            ? pageCodes
            : [.. pageCodes.Where(c => settings.Slots.FirstOrDefault(t => t.Code == c) is not { } t
                    || (!overridden.Contains(t.Kind) && !SlotKinds.PlacedOnly.Contains(t.Kind))),
                .. placedSlots.Select(p => p.Code).Distinct(StringComparer.Ordinal)];
        return (new PageConfig(true, new GptConfig(network, settings.Lazy), cmp, settings.Labels, targeting, slots,
            PrebidFor(settings, prebidCodes, sectionKey, lang, tags, today ?? DateOnly.FromDateTime(DateTime.UtcNow)), placed is null ? null : rejected, house ? HouseConfig.Default : null, RefreshFor(settings, slots)), null);
    }

    /// <summary>
    /// <c>true</c> when refresh is on, the slot type (by code) is refreshable and no enabled, in-date direct deal covers it
    /// for this section (the house decider's "held by a direct deal" test); otherwise null, so the member is omitted.
    /// </summary>
    private static bool? Refreshes(AdsSettings settings, string code, string sectionKey, DateOnly today) =>
        settings.Refresh.Enabled
        && settings.Slots.FirstOrDefault(t => t.Code == code) is { Refreshable: true }
        && !settings.Prebid.Deals.Any(d => d.Kind == DealKinds.Direct && d.ActiveOn(today) && d.Covers(code, sectionKey))
            ? true : null;

    /// <summary>The refresh block: only when refresh is on and at least one slot carries the flag.</summary>
    private static RefreshConfig? RefreshFor(AdsSettings settings, IReadOnlyList<SlotConfig> slots) =>
        settings.Refresh.Enabled && slots.Any(sl => sl.Refresh == true) ? new RefreshConfig(settings.Refresh.Seconds, settings.Refresh.Max) : null;

    private static List<SlotSizes> SizesOf(SlotType type) => type.Sizes.OrderBy(z => z.MinWidth)
        .Select(z => new SlotSizes(z.MinWidth, [.. z.Sizes.Select(a => new[] { a.Width, a.Height })])).ToList();

    private sealed record Accepted(string Code, string Type, SlotConfig Slot);

    /// <summary>
    /// The slots a design placed that the policy accepts, in order, and the ones it refuses with the reason. A page
    /// has at most <c>Placement.MaxPlacedPerPage</c> placed slots, once-only kinds once, and at most the rule's
    /// in-article maximum of in-article slots.
    /// </summary>
    private static (List<Accepted> Accepted, List<PlacedRejection> Rejected) PlaceSlots(AdsSettings settings, SectionRule rule,
        IReadOnlyList<PlacedSlot>? placed, string network, string sectionKey, DateOnly today)
    {
        var accepted = new List<Accepted>();
        var rejected = new List<PlacedRejection>();
        if (placed is null) return (accepted, rejected);
        var places = new HashSet<string>(StringComparer.Ordinal);
        var perKind = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var request in placed)
        {
            string? reason = null;
            var type = settings.Slots.FirstOrDefault(t => t.Code == request.Code);
            if (!places.Add(request.Place)) reason = PlacedReasons.Duplicate;
            else if (type is null || !type.Placeable || SlotKinds.InVideo.Contains(type.Kind)) reason = PlacedReasons.UnknownSlot;
            else if (accepted.Count >= settings.Placement.MaxPlacedPerPage) reason = PlacedReasons.Limit;
            else
            {
                perKind.TryGetValue(type.Kind, out var count);
                if (SlotKinds.MaxPerPage.TryGetValue(type.Kind, out var once) && count >= once) reason = PlacedReasons.KindLimit;
                else if (type.Kind == SlotKinds.InArticle && count >= rule.InArticleMax) reason = PlacedReasons.InArticleMax;
            }
            if (reason is not null || type is null)
            {
                rejected.Add(new PlacedRejection(request.Place, reason!));
                continue;
            }
            perKind[type.Kind] = perKind.GetValueOrDefault(type.Kind) + 1;
            var unit = $"/{network}/{type.AdUnit.Replace("{section}", sectionKey, StringComparison.Ordinal)}";
            var after = type.Kind == SlotKinds.InArticle ? request.After : null;
            var closable = type.Kind == SlotKinds.MobileAnchor ? true : (bool?)null;
            accepted.Add(new Accepted(type.Code, type.Kind,
                new SlotConfig(request.Place, type.Kind, unit, SizesOf(type), type.Reserve, after, closable, Placed: true, Refresh: Refreshes(settings, type.Code, sectionKey, today))));
        }
        return (accepted, rejected);
    }

    /// <summary>Where Site forwards the browser's floors, currency and analytics calls (same origin as the page).</summary>
    public const string FloorsPath = "/_ads/floors";
    public const string CurrencyPath = "/_ads/currency.json";
    public const string AnalyticsPath = "/_ads/analytics";

    /// <summary>The header-bidding block: only enabled bidders, with parameters for the slot types on this page.</summary>
    private static PrebidConfig? PrebidFor(AdsSettings settings, IReadOnlyList<string> slotCodes, string sectionKey, string lang,
        IReadOnlyList<string>? tags, DateOnly today)
    {
        var prebid = settings.Prebid;
        if (!prebid.Enabled) return null;
        var bidders = new List<BidderConfig>();
        foreach (var bidder in prebid.Bidders.Where(b => b.Enabled))
        {
            var parameters = new Dictionary<string, JsonElement>();
            foreach (var code in slotCodes)
                if (bidder.ParamsFor(code) is { } json) parameters[code] = JsonDocument.Parse(json).RootElement.Clone();
            bidders.Add(new BidderConfig(bidder.Code, bidder.Mode, parameters));
        }
        return new PrebidConfig(true, prebid.TimeoutMs, prebid.PbsTimeoutMs, prebid.FailsafeMs, prebid.PbsUrl?.TrimEnd('/'), prebid.AccountId, "USD",
            new PriceGranularity(prebid.Buckets), new FloorsConfig(FloorsPath, CurrencyPath),
            bidders, new AnalyticsConfig(AnalyticsPath, prebid.AnalyticsSamplePercent), Ortb2For(prebid.Contextual, sectionKey, lang, tags), DealsFor(prebid, slotCodes, sectionKey, today), UserIdsFor(prebid));
    }

    /// <summary>The SSP deals running today that cover a slot type of this page and its section; null when there are none.</summary>
    public static DealsConfig? DealsFor(PrebidSettings prebid, IReadOnlyList<string> slotCodes, string sectionKey, DateOnly today)
    {
        var items = new List<DealConfig>();
        foreach (var deal in prebid.Deals)
        {
            if (deal.Kind != DealKinds.Ssp || deal.Bidder is null || !deal.ActiveOn(today)) continue;
            if (prebid.Bidders.FirstOrDefault(b => b.Enabled && b.Code == deal.Bidder) is not { } bidder) continue;
            var covered = slotCodes.Where(code => deal.Covers(code, sectionKey)).ToList();
            if (covered.Count > 0) items.Add(new DealConfig(deal.Bidder, deal.DealId, covered, bidder is { SendDeals: true, Mode: BidderModes.Server } ? true : null));
        }
        return items.Count == 0 ? null : new DealsConfig(prebid.EnforceDealFloors, items);
    }

    /// <summary>The enabled user ID modules; null when none.</summary>
    public static IReadOnlyList<UserIdConfig>? UserIdsFor(PrebidSettings prebid)
    {
        var ids = prebid.UserIds.Where(u => u.Enabled && UserIdNames.All.Contains(u.Name)).Select(u => new UserIdConfig(u.Name, u.Params)).ToList();
        return ids.Count == 0 ? null : ids;
    }

    public const int MaxTags = 10;
    public const int MaxTagLength = 40;

    /// <summary>The tags a page may send: trimmed, no commas or control characters, distinct, at most 10 of at most 40 characters.</summary>
    public static IReadOnlyList<string> CleanTags(IEnumerable<string>? tags)
    {
        var clean = new List<string>();
        foreach (var raw in tags ?? [])
        {
            var tag = new string(raw.Where(c => c != ',' && !char.IsControl(c)).ToArray()).Trim();
            if (tag.Length > MaxTagLength) tag = tag[..MaxTagLength].Trim();
            if (tag.Length == 0 || clean.Contains(tag, StringComparer.OrdinalIgnoreCase)) continue;
            clean.Add(tag);
            if (clean.Count == MaxTags) break;
        }
        return clean;
    }

    /// <summary>
    /// OpenRTB signals for the bidders: <c>site.content</c> with the language, keywords and IAB categories (Content
    /// Taxonomy 3.0), plus <c>site.sectioncat</c>. Null when contextual signals are off or there is nothing to say.
    /// </summary>
    public static JsonObject? Ortb2For(ContextualSettings contextual, string sectionKey, string lang, IReadOnlyList<string>? tags)
    {
        if (!contextual.Enabled) return null;
        var keywords = string.Join(',', CleanTags(tags));
        var categories = contextual.CategoriesFor(sectionKey);
        var content = new JsonObject { ["language"] = lang };
        var site = new JsonObject();
        if (keywords.Length > 0) { content["keywords"] = keywords; site["keywords"] = keywords; }
        if (categories.Count > 0)
        {
            content["cat"] = new JsonArray([.. categories.Select(c => (JsonNode?)c)]);
            content["cattax"] = ContextualSettings.CatTax;
            site["sectioncat"] = new JsonArray([.. categories.Select(c => (JsonNode?)c)]);
            site["pagecat"] = new JsonArray([.. categories.Select(c => (JsonNode?)c)]);
            site["cattax"] = ContextualSettings.CatTax;
        }
        site["content"] = content;
        return new JsonObject { ["site"] = site };
    }

    [GeneratedRegex("^[A-Za-z0-9_.-]{1,64}$")]
    private static partial Regex SafeSegment();
}
