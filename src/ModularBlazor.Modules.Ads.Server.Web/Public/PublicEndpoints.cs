using Microsoft.AspNetCore.Mvc;
using ModularBlazor.Modules.Ads.Server.Core.Pages;
using ModularBlazor.Modules.Ads.Server.UseCases.Public;

namespace ModularBlazor.Modules.Ads.Server.Web.Public;

/// <summary>How long Site and caches keep the public answers: a minute.</summary>
internal static class PublicCache
{
    public const int Seconds = 60;

    public static void Keep(HttpContext http) => http.Response.Headers.CacheControl = $"public, max-age={Seconds}";
}

/// <summary>
/// GET /public/page?post=&amp;section=&amp;lang=&amp;placed=&amp;tags=: the ads of a public page (anonymous; tenant from the host or
/// <c>X-Tenant</c>). 404 problem "No ads: …" when the page has none (off, section off, post off). <c>placed</c> (repeat
/// it, at most 12) are the slots a design placed: <c>code@place</c> with an optional <c>~after</c>. <c>tags</c> (repeat
/// it) are the post's tags.
/// </summary>
public sealed class GetPage : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/page", async (HttpContext http, ISender sender, CancellationToken ct, string? post = null, string? section = null, string? lang = null, [FromQuery] string[]? placed = null, [FromQuery] string[]? tags = null) =>
            {
                PublicCache.Keep(http);
                return (await sender.Send(new GetPageConfigQuery(post, section, lang, placed, tags), ct)).ToOkResult();
            })
            .AllowAnonymous()
            .WithName("Ads_GetPageConfig")
            .WithSummary("The ads of a public page: GAM network, consent tool, label, targeting and slots (and the ones a design placed).");
}

/// <summary>GET /public/ads.txt: the site's ads.txt (anonymous).</summary>
public sealed class GetAdsTxt : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/ads.txt", async (HttpContext http, ISender sender, CancellationToken ct) =>
            {
                var result = await sender.Send(new GetAdsTxtQuery(), ct);
                if (!result.IsSuccess) return (IResult)result.ToProblem();
                PublicCache.Keep(http);
                return Results.Text(result.Value, "text/plain; charset=utf-8");
            })
            .AllowAnonymous()
            .WithName("Ads_GetAdsTxt")
            .WithSummary("The site's ads.txt.")
            .Produces<string>(StatusCodes.Status200OK, "text/plain");
}
