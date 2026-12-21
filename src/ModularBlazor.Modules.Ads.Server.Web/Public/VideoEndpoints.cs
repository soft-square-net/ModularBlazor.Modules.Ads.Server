using ModularBlazor.Modules.Ads.Server.Core.Video;
using ModularBlazor.Modules.Ads.Server.UseCases.Video;

namespace ModularBlazor.Modules.Ads.Server.Web.Public;

/// <summary>
/// GET /public/plan: the ad plan MudTail's video player reads (anonymous). Never cached, like the house ads: it depends on
/// the viewer's country, the day and what was shown so far. 204 when the video has no ads.
/// </summary>
public sealed class GetVideoPlan : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/plan", async (HttpContext http, ISender sender, CancellationToken ct, string? section = null, string? lang = null,
                string? post = null, double? duration = null, string? device = null, string? page = null) =>
            {
                http.Response.Headers.CacheControl = "private, no-store";
                var result = await sender.Send(new GetVideoPlanQuery(section, lang, post, duration, device, page), ct);
                if (!result.IsSuccess) return (Microsoft.AspNetCore.Http.IResult)result.ToProblem();
                return result.Value.Plan is { } plan ? Results.Json(plan) : Results.NoContent();
            })
            .AllowAnonymous()
            .WithName("Ads_GetVideoPlan")
            .WithSummary("The ad plan of a video: its breaks and the ads that fill them (a sponsorship, a house campaign or Google). 204 without ads.")
            .Produces<VideoPlan>()
            .Produces(StatusCodes.Status204NoContent);
}

/// <summary>
/// POST /public/video-events: the video player's own report (its <c>reportUrl</c>), anonymous. Counts our ads' impressions
/// and clicks with the house ads'; everything else in the report is ignored and nothing about the viewer is kept.
/// </summary>
public sealed class PostVideoEvents : IEndpoint
{
    public const int MaxBodyBytes = 32 * 1024;

    public sealed record VideoEventsBody(List<VideoEventBody> Events);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapPost("/video-events", async (HttpContext http, VideoEventsBody body, ISender sender, CancellationToken ct) =>
            {
                if (http.Request.ContentLength is > MaxBodyBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
                var result = await sender.Send(new RecordVideoEventsCommand(body.Events), ct);
                return result.IsSuccess ? Results.NoContent() : (Microsoft.AspNetCore.Http.IResult)result.ToProblem();
            })
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(MaxBodyBytes))
            .AllowAnonymous()
            .WithName("Ads_PostVideoEvents")
            .WithSummary("The video player's report: counts impressions and clicks of our own ads in videos.")
            .Produces(StatusCodes.Status204NoContent);
}
