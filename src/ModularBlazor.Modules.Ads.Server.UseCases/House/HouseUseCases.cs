using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using ModularBlazor.Modules.Ads.Server.Core.AdsOff;
using ModularBlazor.Modules.Ads.Server.Core.Campaigns;
using ModularBlazor.Modules.Ads.Server.Core.House;
using ModularBlazor.Modules.Ads.Server.Core.Pages;
using ModularBlazor.Modules.Ads.Server.Core.Settings;
using ModularBlazor.Modules.Ads.Server.UseCases.Prebid;
using ModularBlazor.Modules.Ads.Server.UseCases.Settings;

namespace ModularBlazor.Modules.Ads.Server.UseCases.House;

/// <summary>One slot of the page, as the page sends it (<c>type</c> is the slot type's code).</summary>
public sealed record HouseSlotBody(string Code, string Type, int? Width = null, int? Height = null);

/// <summary>The page view: where it is, who looks (device) and whether an auction may run (consent).</summary>
public sealed record HouseBody(string? Section, string? Lang, string? Post, bool Auction, string? Device, List<HouseSlotBody> Slots);

/// <summary>The creative to draw: plain data, never HTML. <c>image</c> is the site's own address (<c>/_ads/media/{id}</c>).</summary>
public sealed record HouseCreativeReply(int Id, string Kind,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Width,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Height,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Alt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Title,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Sponsor,
    string Image, string Click);

/// <summary>
/// A CPM campaign's offer to the page's Prebid auction: <c>cpm</c> is USD per thousand views (at most four decimals), the
/// creative is drawn if the bid wins. The page applies its own floors.
/// </summary>
public sealed record HouseBidReply(decimal Cpm, string Currency, HouseCreativeReply Creative);

/// <summary>
/// The answer for one slot. <c>bid</c> is only present on a <c>bid</c> outcome, when a CPM campaign may compete in the
/// auction (the request said <c>auction</c> and a campaign is eligible).
/// </summary>
public sealed record HouseSlotReply(string Outcome, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] HouseCreativeReply? Creative = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] HouseBidReply? Bid = null);

/// <summary>An entry for every requested slot code.</summary>
public sealed record HouseReply(Dictionary<string, HouseSlotReply> Slots);

public sealed record GetHouseQuery(HouseBody Body) : IQuery<Result<HouseReply>>;

/// <summary>What serves a creative's picture: the bytes (from Storage), or an address to send the browser to.</summary>
public sealed record HouseMedia(byte[]? Content, string? ContentType, string? RedirectTo);

public sealed record GetHouseMediaQuery(int CreativeId) : IQuery<Result<HouseMedia>>;

/// <summary>One thing the page saw; <c>type</c> is <c>shown</c>, <c>click</c>, <c>won</c> (the house bid won the auction) or <c>lost</c> (it took part and lost).</summary>
public sealed record HouseEventBody(string Type, int Creative, string Slot);

public sealed record RecordHouseEventsCommand(List<HouseEventBody> Events) : ICommand<Result>;

/// <summary>A picture fetched from Storage's public address.</summary>
public sealed record StoredPicture(string ContentType, byte[] Content);

/// <summary>Fetches a file by the platform's public storage path (implemented in Infrastructure, over the gateway).</summary>
public interface IStoredPictures
{
    /// <summary>Whether the gateway address is set (without it the browser is sent to the storage address instead).</summary>
    bool Available { get; }

    /// <summary>The picture, or null when Storage does not give one (missing, not public, not an image, too big).</summary>
    Task<StoredPicture?> FetchAsync(string publicPath, CancellationToken ct);
}

/// <summary>The campaigns and creatives serving, read for the decision and for the page config.</summary>
public sealed class HouseCatalog(IReadRepository<Campaign> campaigns, IReadRepository<Creative> creatives, IReadRepository<HouseStat> stats)
{
    /// <summary>Whether any approved creative of an active campaign that has not ended exists (the page then offers the house call).</summary>
    public async Task<bool> AnyAsync(int today, CancellationToken ct)
    {
        var live = (await campaigns.ListAsync(new LiveCampaignsSpec(today), ct)).Select(c => c.Id).ToList();
        return live.Count > 0 && await creatives.AnyAsync(new ApprovedCreativesOfCampaignsSpec(live), ct);
    }

    /// <summary>Every campaign serving today with its approved creatives and its views so far.</summary>
    public async Task<IReadOnlyList<HouseCandidate>> ServingAsync(int today, CancellationToken ct)
    {
        var serving = await campaigns.ListAsync(new ServingCampaignsSpec(today), ct);
        if (serving.Count == 0) return [];
        var ids = serving.Select(c => c.Id).ToList();
        var ads = (await creatives.ListAsync(new ApprovedCreativesOfCampaignsSpec(ids), ct)).ToLookup(c => c.CampaignId);
        var shown = (await stats.ListAsync(new HouseStatsOfCampaignsSpec(ids), ct)).GroupBy(s => s.CampaignId).ToDictionary(g => g.Key, g => g.Sum(s => s.Shown));
        return [.. serving.Where(c => ads[c.Id].Any()).Select(c => HouseCandidate.Of(c, ads[c.Id], shown.GetValueOrDefault(c.Id)))];
    }
}

public sealed partial class HouseHandlers(AdsSettingsReader reader, IReadRepository<AdsOffPost> off, IReadRepository<Creative> creatives,
    IReadRepository<Campaign> campaigns, IRepository<HouseStat> stats, HouseCatalog catalog, IRequestHeaders headers, IStoredPictures pictures,
    TimeProvider clock) :
    IQueryHandler<GetHouseQuery, Result<HouseReply>>,
    IQueryHandler<GetHouseMediaQuery, Result<HouseMedia>>,
    ICommandHandler<RecordHouseEventsCommand, Result>
{
    public const int MaxSlots = 20;
    public const int MediaSeconds = 3600;

    public async ValueTask<Result<HouseReply>> Handle(GetHouseQuery query, CancellationToken ct)
    {
        var body = query.Body;
        if (body?.Slots is not { Count: > 0 and <= MaxSlots } slots) return Result<HouseReply>.Invalid(new ValidationError($"Send 1 to {MaxSlots} slots."));
        if (slots.Any(s => s is null || !Part().IsMatch(s.Code ?? "") || s.Type is not { Length: > 0 and <= 64 }))
            return Result<HouseReply>.Invalid(new ValidationError("A slot needs a code (letters, digits and - _ . :, at most 64) and a type."));

        var settings = (await reader.CurrentAsync(ct)).Settings;
        var reply = new Dictionary<string, HouseSlotReply>(StringComparer.Ordinal);
        foreach (var slot in slots) reply[slot.Code] = new HouseSlotReply(HouseOutcomes.Bid);
        if (!settings.Enabled) return new HouseReply(reply);

        var today = HouseDecider.DayNumberOf(clock.GetUtcNow());
        var post = body.Post?.Trim();
        var postOff = post is { Length: > 0 } && await off.AnyAsync(new AdsOffByPublicIdSpec(post), ct);
        var context = new HouseContext(settings, PublicText.Segment(body.Section), body.Lang, postOff, body.Auction,
            body.Device is FloorDevices.Mobile or FloorDevices.Desktop ? body.Device : null,
            headers.Get(settings.Prebid.GeoHeader)?.Trim(), today);
        if (postOff) return new HouseReply(reply);

        var candidates = await catalog.ServingAsync(today, ct);
        foreach (var slot in slots)
        {
            var decision = HouseDecider.Decide(context, new HouseSlot(slot.Code, slot.Type, Positive(slot.Width), Positive(slot.Height)), candidates);
            if (decision.Creative is { } c)
            {
                reply[slot.Code] = new HouseSlotReply(decision.Outcome, Reply(c));
                continue;
            }
            reply[slot.Code] = HouseDecider.BidFor(context, new HouseSlot(slot.Code, slot.Type, Positive(slot.Width), Positive(slot.Height)), candidates) is { } bid
                ? new HouseSlotReply(HouseOutcomes.Bid, null, new HouseBidReply(bid.CpmUsd, CampaignData.Usd, Reply(bid.Creative)))
                : new HouseSlotReply(HouseOutcomes.Bid);
        }
        return new HouseReply(reply);
    }

    public async ValueTask<Result<HouseMedia>> Handle(GetHouseMediaQuery query, CancellationToken ct)
    {
        var creative = await creatives.FirstOrDefaultAsync(new CreativeByIdSpec(query.CreativeId), ct);
        // One answer for every reason the picture is not to be shown: nobody learns what exists but is not serving.
        var none = Result<HouseMedia>.NotFound("No such picture.");
        if (creative is null || creative.Status != CreativeStatuses.Approved) return none;
        var campaign = await campaigns.FirstOrDefaultAsync(new CampaignByIdSpec(creative.CampaignId), ct);
        var today = HouseDecider.DayNumberOf(clock.GetUtcNow());
        if (campaign is null || campaign.Status != CampaignStatuses.Active || today < campaign.FromDay || today > campaign.ToDay) return none;
        if (!(await reader.CurrentAsync(ct)).Settings.Enabled) return none;

        if (!AdAddresses.IsPublicStorage(creative.ImageUrl)) return new HouseMedia(null, null, creative.ImageUrl);
        if (!pictures.Available) return new HouseMedia(null, null, creative.ImageUrl);
        var picture = await pictures.FetchAsync(creative.ImageUrl, ct);
        return picture is null ? none : new HouseMedia(picture.Content, picture.ContentType, null);
    }

    public async ValueTask<Result> Handle(RecordHouseEventsCommand command, CancellationToken ct)
    {
        var events = command.Events;
        if (events is not { Count: <= HouseEvents.MaxEvents }) return Result.Invalid(new ValidationError($"At most {HouseEvents.MaxEvents} events."));
        var settings = (await reader.CurrentAsync(ct)).Settings;
        if (!settings.Enabled || events.Count == 0) return Result.Success();

        var wanted = events.Where(e => e is not null && e.Type is HouseEventTypes.Shown or HouseEventTypes.Click or HouseEventTypes.Won or HouseEventTypes.Lost).ToList();
        var ids = wanted.Select(e => e.Creative).Distinct().ToList();
        var known = (await creatives.ListAsync(new ApprovedCreativesByIdsSpec(ids), ct)).ToDictionary(c => c.Id);
        var tier = settings.TierOf(headers.Get(settings.Prebid.GeoHeader)?.Trim());
        var day = HouseDecider.DayNumberOf(clock.GetUtcNow());
        var counters = new Dictionary<HouseStatKey, (long Shown, long Clicks, long Won, long Lost)>();
        foreach (var e in wanted)
        {
            if (!known.TryGetValue(e.Creative, out var creative)) continue; // unknown or not approved: ignored without a word
            var key = new HouseStatKey(day, creative.CampaignId, creative.Id, tier, HouseEvents.SlotTypeOf(settings, e.Slot));
            var have = counters.GetValueOrDefault(key);
            counters[key] = e.Type switch
            {
                HouseEventTypes.Shown => have with { Shown = have.Shown + 1 },
                HouseEventTypes.Click => have with { Clicks = have.Clicks + 1 },
                HouseEventTypes.Won => have with { Won = have.Won + 1 },
                _ => have with { Lost = have.Lost + 1 }
            };
        }
        // A counter's first write of the day can collide with another request's (the unique index refuses the second);
        // that request fails and its events are lost, which counting views tolerates.
        foreach (var (key, add) in counters)
        {
            if (await stats.FirstOrDefaultAsync(new HouseStatByKeySpec(key), ct) is { } row)
            {
                row.Add(add.Shown, add.Clicks, add.Won, add.Lost);
                await stats.UpdateAsync(row, ct);
                continue;
            }
            var created = new HouseStat(key);
            created.Add(add.Shown, add.Clicks, add.Won, add.Lost);
            await stats.AddAsync(created, ct);
        }
        return Result.Success();
    }

    private static HouseCreativeReply Reply(Creative c) => new(c.Id, c.Kind, c.Width, c.Height, c.Alt, c.Title, c.SponsorName,
        HouseConfig.PictureOf(c), c.ClickUrl);

    private static int? Positive(int? size) => size is > 0 and <= 10_000 ? size : null;

    [GeneratedRegex("^[A-Za-z0-9_.:-]{1,64}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex Part();
}

/// <summary>Values an anonymous request may bring into an answer.</summary>
internal static partial class PublicText
{
    /// <summary>A section key or a post's public id (letters, digits and <c>_ . -</c>); null for anything else.</summary>
    public static string? Segment(string? value) => value?.Trim() is { } text && Part().IsMatch(text) ? text : null;

    [GeneratedRegex("^[A-Za-z0-9_.-]{1,64}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex Part();
}

public sealed class ApprovedCreativesByIdsSpec : Specification<Creative>
{
    public ApprovedCreativesByIdsSpec(IReadOnlyCollection<int> ids) =>
        Query.AsNoTracking().Where(c => ids.Contains(c.Id) && c.Status == CreativeStatuses.Approved);
}
