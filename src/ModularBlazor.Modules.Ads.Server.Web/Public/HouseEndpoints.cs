using Microsoft.AspNetCore.Http.Features;
using ModularBlazor.Modules.Ads.Server.UseCases.House;

namespace ModularBlazor.Modules.Ads.Server.Web.Public;

/// <summary>
/// POST /public/house: which of the page's slots our own ads fill (anonymous). Never cached: the answer depends on the
/// viewer's country (the CDN header), the day and what was shown so far. At most 20 slots.
/// </summary>
public sealed class PostHouse : IEndpoint
{
    public const int MaxBodyBytes = 8 * 1024;

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapPost("/house", async (HttpContext http, HouseBody body, ISender sender, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "private, no-store";
                if (http.Request.ContentLength is > MaxBodyBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
                var result = await sender.Send(new GetHouseQuery(body), ct);
                return result.IsSuccess ? Results.Json(result.Value) : (Microsoft.AspNetCore.Http.IResult)result.ToProblem();
            })
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(MaxBodyBytes))
            .AllowAnonymous()
            .WithName("Ads_PostHouse")
            .WithSummary("Which slots house ads fill (a sponsorship or a CPM campaign) and the creative to draw; the rest are left to the auction, with an optional house bid when a CPM campaign may compete.")
            .Produces<HouseReply>();
}

/// <summary>POST /public/house-events: shown, click, won and lost counts for house creatives (anonymous, no viewer data kept). At most 20 events.</summary>
public sealed class PostHouseEvents : IEndpoint
{
    public const int MaxBodyBytes = 4 * 1024;

    public sealed record EventsBody(List<HouseEventBody> Events);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapPost("/house-events", async (HttpContext http, EventsBody body, ISender sender, CancellationToken ct) =>
            {
                if (http.Request.ContentLength is > MaxBodyBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
                var result = await sender.Send(new RecordHouseEventsCommand(body.Events), ct);
                return result.IsSuccess ? Results.NoContent() : (Microsoft.AspNetCore.Http.IResult)result.ToProblem();
            })
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(MaxBodyBytes))
            .AllowAnonymous()
            .WithName("Ads_PostHouseEvents")
            .WithSummary("Report that house creatives were shown, clicked, won an auction or lost one (counted per day, campaign, creative, tier and slot).")
            .Produces(StatusCodes.Status204NoContent);
}

/// <summary>
/// GET /public/media/{creativeId}: the picture of an approved creative of an active campaign inside its days, kept an
/// hour by caches (anonymous). Any other file, and any creative not serving, is 404. Streamed from Storage when the
/// gateway address is set (<c>Ads:Media:ApiBaseUrl</c>), else a 302 to the picture's address.
/// </summary>
public sealed class GetHouseMedia : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/media/{creativeId:int}", async (HttpContext http, int creativeId, ISender sender, CancellationToken ct) =>
            {
                var result = await sender.Send(new GetHouseMediaQuery(creativeId), ct);
                if (!result.IsSuccess) return (Microsoft.AspNetCore.Http.IResult)result.ToProblem();
                http.Response.Headers.CacheControl = $"public, max-age={HouseHandlers.MediaSeconds}";
                http.Response.Headers["X-Content-Type-Options"] = "nosniff";
                var media = result.Value;
                return media.Content is { } bytes ? Results.File(bytes, media.ContentType) : Results.Redirect(media.RedirectTo!);
            })
            .AllowAnonymous()
            .WithName("Ads_GetHouseMedia")
            .WithSummary("The stored picture of a house creative that is serving (404 otherwise).")
            .Produces(StatusCodes.Status200OK, contentType: "image/png", additionalContentTypes: ["image/jpeg", "image/gif", "image/webp", "image/avif"])
            .Produces(StatusCodes.Status302Found);
}
