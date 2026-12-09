using ModularBlazor.Modules.Ads.Server.UseCases.AdsOff;

namespace ModularBlazor.Modules.Ads.Server.Web.AdsOff;

/// <summary>GET /ads-off?search=&amp;page=&amp;pageSize=: posts shown without ads, newest first.</summary>
public sealed class List : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/", async (ISender sender, CancellationToken ct, string? search = null, int page = 1, int pageSize = 20) =>
                (await sender.Send(new ListAdsOffQuery(search, page, pageSize), ct)).ToOkResult())
            .RequirePermission(AdsPermissions.Posts)
            .WithName("Ads_ListAdsOffPosts")
            .WithSummary("Posts shown without ads.");
}

/// <summary>PUT /ads-off/{publicId}: show the post without ads.</summary>
public sealed class TurnOff : IEndpoint
{
    public sealed record AdsOffRequest(string? Reason);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapPut("/{publicId}", async (string publicId, AdsOffRequest request, ISender sender, CancellationToken ct) =>
                (await sender.Send(new TurnAdsOffCommand(publicId, request.Reason), ct)).ToOkResult())
            .RequirePermission(AdsPermissions.Posts)
            .WithName("Ads_TurnAdsOff")
            .WithSummary("Show a post without ads.");
}

/// <summary>DELETE /ads-off/{publicId}: show ads on the post again.</summary>
public sealed class TurnOn : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapDelete("/{publicId}", async (string publicId, ISender sender, CancellationToken ct) =>
                (await sender.Send(new TurnAdsOnCommand(publicId), ct)).ToNoContentResult())
            .RequirePermission(AdsPermissions.Posts)
            .WithName("Ads_TurnAdsOn")
            .WithSummary("Show ads on a post again.");
}
