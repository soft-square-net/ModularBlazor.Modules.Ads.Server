using ModularBlazor.Modules.Ads.Server.Core.AdsOff;
using ModularBlazor.Modules.Ads.Server.Core.Campaigns;
using ModularBlazor.Modules.Ads.Server.Core.House;
using ModularBlazor.Modules.Ads.Server.Core.Settings;
using ModularBlazor.Modules.Ads.Server.Core.Video;
using ModularBlazor.Modules.Ads.Server.UseCases.House;
using ModularBlazor.Modules.Ads.Server.UseCases.Prebid;
using ModularBlazor.Modules.Ads.Server.UseCases.Settings;

namespace ModularBlazor.Modules.Ads.Server.UseCases.Video;

/// <summary>The ad plan of one video on a public page (anonymous); a null plan is a video without ads.</summary>
/// <param name="Duration">The video's length in seconds; null when unknown or live.</param>
/// <param name="Page">The page's public address, passed to Google; anything but https is left out.</param>
public sealed record GetVideoPlanQuery(string? Section, string? Language, string? Post, double? Duration, string? Device, string? Page)
    : IQuery<Result<VideoPlanReply>>;

public sealed record VideoPlanReply(VideoPlan? Plan);

/// <summary>What the player reports: one entry of its batch. Only our own ads' impressions and clicks are counted.</summary>
public sealed record VideoEventBody(string? Event, string? AdId);

public sealed record RecordVideoEventsCommand(List<VideoEventBody> Events) : ICommand<Result>;

public sealed class VideoHandlers(AdsSettingsReader reader, IReadRepository<AdsOffPost> off, HouseCatalog catalog, IRequestHeaders headers,
    ISender sender, TimeProvider clock) :
    IQueryHandler<GetVideoPlanQuery, Result<VideoPlanReply>>,
    ICommandHandler<RecordVideoEventsCommand, Result>
{
    public const int MaxEvents = 200;

    public async ValueTask<Result<VideoPlanReply>> Handle(GetVideoPlanQuery query, CancellationToken ct)
    {
        var settings = (await reader.CurrentAsync(ct)).Settings;
        if (!settings.Enabled || !settings.Video.Enabled) return new VideoPlanReply(null);
        var post = PublicText.Segment(query.Post);
        if (post is not null && await off.AnyAsync(new AdsOffByPublicIdSpec(post), ct)) return new VideoPlanReply(null);

        var today = HouseDecider.DayNumberOf(clock.GetUtcNow());
        var context = new HouseContext(settings, PublicText.Segment(query.Section), query.Language, PostOff: false, Auction: true,
            query.Device is FloorDevices.Mobile or FloorDevices.Desktop ? query.Device : null, headers.Get(settings.Prebid.GeoHeader)?.Trim(), today);
        var seconds = query.Duration is > 0 and var length && double.IsFinite(length) ? length : (double?)null;
        var page = AdAddresses.IsHttps(query.Page) ? query.Page : null;
        return new VideoPlanReply(VideoPlanBuilder.Build(context, await catalog.ServingAsync(today, ct), seconds, post, page));
    }

    public async ValueTask<Result> Handle(RecordVideoEventsCommand command, CancellationToken ct)
    {
        if (command.Events is not { Count: <= MaxEvents } events) return Result.Invalid(new ValidationError($"At most {MaxEvents} events."));
        var ours = new List<HouseEventBody>();
        foreach (var e in events)
        {
            var type = e?.Event switch { "impression" => HouseEventTypes.Shown, "click" => HouseEventTypes.Click, _ => null };
            if (type is not null && VideoAdId.TryParse(e!.AdId, out var slot, out var creative)) ours.Add(new HouseEventBody(type, creative, slot));
        }
        // The house ads' own counters, by the same rules (approved creatives only, one row per day, tier and slot type).
        foreach (var batch in ours.Chunk(HouseEvents.MaxEvents))
        {
            var result = await sender.Send(new RecordHouseEventsCommand([.. batch]), ct);
            if (!result.IsSuccess) return result;
        }
        return Result.Success();
    }
}
