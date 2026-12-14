using System.Text.Json;
using System.Text.Json.Nodes;
using ModularBlazor.Modules.Ads.Server.Core.Prebid;
using ModularBlazor.Modules.Ads.Server.Core.Stats;
using ModularBlazor.Modules.Ads.Server.UseCases.Prebid;
using ModularBlazor.Modules.Ads.Server.Web.Public;

namespace ModularBlazor.Modules.Ads.Server.Web.Prebid;

/// <summary>Reads the current request's headers for the use cases (the viewer's country).</summary>
internal sealed class HttpRequestHeaders(IHttpContextAccessor http) : IRequestHeaders
{
    public string? Get(string name) => http.HttpContext?.Request.Headers[name].FirstOrDefault();
}

/// <summary>GET /public/floors: the Prebid Floors data for the viewer's tier (tier from the CDN's country header).</summary>
public sealed class GetFloors : IEndpoint
{
    public const int Seconds = 300;

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/floors", async (HttpContext http, ISender sender, CancellationToken ct) =>
            {
                var result = await sender.Send(new GetFloorsQuery(), ct);
                if (!result.IsSuccess) return (Microsoft.AspNetCore.Http.IResult)result.ToProblem();
                http.Response.Headers.CacheControl = $"public, max-age={Seconds}";
                http.Response.Headers.Vary = result.Value.VaryHeader;
                return Results.Json(result.Value.Data);
            })
            .AllowAnonymous()
            .WithName("Ads_GetFloors")
            .WithSummary("The Prebid floors for the viewer's pricing tier (JSON, Prebid Floors schema v2).")
            .Produces<JsonObject>();
}

/// <summary>GET /public/currency.json: Prebid's currency conversion file (USD base).</summary>
public sealed class GetCurrencyFile : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/currency.json", async (HttpContext http, ISender sender, CancellationToken ct) =>
            {
                var result = await sender.Send(new GetCurrencyFileQuery(), ct);
                if (!result.IsSuccess) return (Microsoft.AspNetCore.Http.IResult)result.ToProblem();
                http.Response.Headers.CacheControl = $"public, max-age={GetFloors.Seconds}";
                return Results.Json(result.Value);
            })
            .AllowAnonymous()
            .WithName("Ads_GetCurrencyFile")
            .WithSummary("Prebid's conversionRateFile: the exchange rates to and from USD.")
            .Produces<JsonObject>();
}

/// <summary>POST /public/analytics: a page view's auction summaries, counted per day, tier, bidder, slot, size, outcome and CPM bucket.</summary>
public sealed class PostAnalytics : IEndpoint
{
    /// <summary>One event as the plugin sends it.</summary>
    public sealed record EventBody(string Bidder, string SlotType, string Size, string Outcome, decimal? Cpm, string? Reason = null, string? DealId = null)
    {
        public BidEvent ToEvent() => new(Bidder, SlotType, Size, Outcome, Cpm, Reason, DealId);
    }

    public sealed record ReportBody(int Sample, List<EventBody> Events);

    public const int MaxBodyBytes = 8 * 1024;

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapPost("/analytics", async (HttpContext http, ReportBody body, ISender sender, CancellationToken ct) =>
            {
                if (http.Request.ContentLength is > MaxBodyBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
                var report = new BidReport(body.Sample, [.. body.Events.Select(e => e.ToEvent())]);
                var result = await sender.Send(new RecordBidReportCommand(report), ct);
                return result.IsSuccess ? Results.NoContent() : (Microsoft.AspNetCore.Http.IResult)result.ToProblem();
            })
            .AllowAnonymous()
            .WithName("Ads_PostAnalytics")
            .WithSummary("Report a page view's header-bidding results (sampled by the page).")
            .Produces(StatusCodes.Status204NoContent);
}

/// <summary>
/// GET /internal/pbs/stored: our Prebid Server's stored-requests fetcher (<c>?request-ids=[…]&amp;imp-ids=[…]</c>, JSON
/// arrays). Guarded by the host secret <c>Ads:Pbs:Token</c>, sent as <c>X-Pbs-Token</c> or <c>?token=</c>.
/// </summary>
public sealed class GetPbsStored : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/stored", async (HttpContext http, ISender sender, CancellationToken ct) =>
            {
                var q = http.Request.Query;
                var token = http.Request.Headers["X-Pbs-Token"].FirstOrDefault() ?? q["token"].FirstOrDefault();
                var result = await sender.Send(new GetPbsStoredQuery(token, Ids(q["request-ids"]), Ids(q["imp-ids"])), ct);
                return result.IsSuccess ? Results.Json(result.Value) : (Microsoft.AspNetCore.Http.IResult)result.ToProblem();
            })
            .AllowAnonymous()
            .WithName("Ads_GetPbsStored")
            .WithSummary("Stored requests and imps for Prebid Server (token required).")
            .Produces<JsonObject>();

    private static List<string> Ids(Microsoft.Extensions.Primitives.StringValues values)
    {
        try { return JsonSerializer.Deserialize<List<string>>(values.FirstOrDefault() ?? "[]") ?? []; }
        catch (JsonException) { return []; }
    }
}

/// <summary>GET /prebid/line-items: the GAM line items the price buckets need (a dry-run plan).</summary>
public sealed class GetLineItemPlan : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/line-items", async (ISender sender, CancellationToken ct) => (await sender.Send(new GetLineItemPlanQuery(), ct)).ToOkResult())
            .RequirePermission(AdsPermissions.Settings)
            .WithName("Ads_GetLineItemPlan")
            .WithSummary("The GAM line items header bidding would need (a plan; nothing is created).");
}

/// <summary>GET /prebid/measurement?days=14: bids, wins and timeouts per tier and bidder, and floor suggestions.</summary>
public sealed class GetMeasurement : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/measurement", async (ISender sender, CancellationToken ct, int days = 14) =>
                (await sender.Send(new GetMeasurementQuery(days), ct)).ToOkResult())
            .RequirePermission(AdsPermissions.Reports)
            .WithName("Ads_GetMeasurement")
            .WithSummary("The header-bidding measurement and a suggested floor per tier.");
}
