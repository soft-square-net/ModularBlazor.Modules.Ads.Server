using ModularBlazor.Modules.Ads.Server.Core.Campaigns;
using ModularBlazor.Modules.Ads.Server.Core.House;
using ModularBlazor.Modules.Ads.Server.UseCases.House;
using ModularBlazor.Modules.Ads.Server.UseCases.Campaigns;

namespace ModularBlazor.Modules.Ads.Server.Web.Campaigns;

// Reading needs ads.campaigns or ads.approve (an approver must see what they approve); editing needs ads.campaigns;
// approving and rejecting need ads.approve.

/// <summary>GET /advertisers?search=&amp;page=&amp;pageSize=: advertisers by name.</summary>
public sealed class ListAdvertisers : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/", async (ISender sender, CancellationToken ct, string? search = null, int page = 1, int pageSize = 20) =>
                (await sender.Send(new ListAdvertisersQuery(search, page, pageSize), ct)).ToOkResult())
            .RequirePermission(AdsPermissions.Campaigns, AdsPermissions.Approve)
            .WithName("Ads_ListAdvertisers")
            .WithSummary("The house advertisers.");
}

/// <summary>POST /advertisers.</summary>
public sealed class CreateAdvertiser : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapPost("/", async (AdvertiserData advertiser, ISender sender, CancellationToken ct) =>
                (await sender.Send(new CreateAdvertiserCommand(advertiser), ct)).ToCreatedResult(a => $"/api/ads/advertisers/{a.Id}"))
            .RequirePermission(AdsPermissions.Campaigns)
            .WithName("Ads_CreateAdvertiser")
            .WithSummary("Add an advertiser.");
}

/// <summary>PUT /advertisers/{id}; <c>basedOn</c> is the version the editor opened.</summary>
public sealed class UpdateAdvertiser : IEndpoint
{
    public sealed record AdvertiserSave(int BasedOn, AdvertiserData Advertiser);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapPut("/{id:int}", async (int id, AdvertiserSave save, ISender sender, CancellationToken ct) =>
                (await sender.Send(new UpdateAdvertiserCommand(id, save.BasedOn, save.Advertiser), ct)).ToOkResult())
            .RequirePermission(AdsPermissions.Campaigns)
            .WithName("Ads_UpdateAdvertiser")
            .WithSummary("Change an advertiser (409 when someone saved since).");
}

/// <summary>GET /campaigns?advertiserId=&amp;search=&amp;page=&amp;pageSize=: campaigns, newest first.</summary>
public sealed class ListCampaigns : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/", async (ISender sender, CancellationToken ct, int? advertiserId = null, string? search = null, int page = 1, int pageSize = 20) =>
                (await sender.Send(new ListCampaignsQuery(advertiserId, search, page, pageSize), ct)).ToOkResult())
            .RequirePermission(AdsPermissions.Campaigns, AdsPermissions.Approve)
            .WithName("Ads_ListCampaigns")
            .WithSummary("The house campaigns.");
}

/// <summary>GET /campaigns/options: the slot types, tiers and currencies a campaign chooses from.</summary>
public sealed class GetCampaignOptions : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/options", async (ISender sender, CancellationToken ct) => (await sender.Send(new GetCampaignOptionsQuery(), ct)).ToOkResult())
            .RequirePermission(AdsPermissions.Campaigns, AdsPermissions.Approve)
            .WithName("Ads_GetCampaignOptions")
            .WithSummary("Slot types, country tiers and currencies for the campaign form.");
}

/// <summary>GET /campaigns/{id}: a campaign with its creatives.</summary>
public sealed class GetCampaign : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/{id:int}", async (int id, ISender sender, CancellationToken ct) =>
                (await sender.Send(new GetCampaignQuery(id), ct)).ToOkResult())
            .RequirePermission(AdsPermissions.Campaigns, AdsPermissions.Approve)
            .WithName("Ads_GetCampaign")
            .WithSummary("A campaign and its creatives.");
}

/// <summary>POST /campaigns (409 when a sponsorship's days are booked).</summary>
public sealed class CreateCampaign : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapPost("/", async (CampaignData campaign, ISender sender, CancellationToken ct) =>
                (await sender.Send(new CreateCampaignCommand(campaign), ct)).ToCreatedResult(c => $"/api/ads/campaigns/{c.Id}"))
            .RequirePermission(AdsPermissions.Campaigns)
            .WithName("Ads_CreateCampaign")
            .WithSummary("Add a campaign (409 when a sponsorship's slots are booked for those days).");
}

/// <summary>PUT /campaigns/{id}; <c>basedOn</c> is the version the editor opened.</summary>
public sealed class UpdateCampaign : IEndpoint
{
    public sealed record CampaignSave(int BasedOn, CampaignData Campaign);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapPut("/{id:int}", async (int id, CampaignSave save, ISender sender, CancellationToken ct) =>
                (await sender.Send(new UpdateCampaignCommand(id, save.BasedOn, save.Campaign), ct)).ToOkResult())
            .RequirePermission(AdsPermissions.Campaigns)
            .WithName("Ads_UpdateCampaign")
            .WithSummary("Change a campaign (409 when someone saved since, or the days are booked).");
}

/// <summary>POST /campaigns/{id}/creatives: a new creative, a draft until approved.</summary>
public sealed class CreateCreative : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapPost("/{id:int}/creatives", async (int id, CreativeData creative, ISender sender, CancellationToken ct) =>
                (await sender.Send(new CreateCreativeCommand(id, creative), ct)).ToCreatedResult(c => $"/api/ads/creatives/{c.Id}"))
            .RequirePermission(AdsPermissions.Campaigns)
            .WithName("Ads_CreateCreative")
            .WithSummary("Add a creative to a campaign; it waits for approval.");
}

/// <summary>PUT /creatives/{id}: any change returns it to draft.</summary>
public sealed class UpdateCreative : IEndpoint
{
    public sealed record CreativeSave(int BasedOn, CreativeData Creative);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapPut("/{id:int}", async (int id, CreativeSave save, ISender sender, CancellationToken ct) =>
                (await sender.Send(new UpdateCreativeCommand(id, save.BasedOn, save.Creative), ct)).ToOkResult())
            .RequirePermission(AdsPermissions.Campaigns)
            .WithName("Ads_UpdateCreative")
            .WithSummary("Change a creative; a changed one returns to draft.");
}

/// <summary>What a reviewer sends: the version they saw, and for a rejection why.</summary>
public sealed record CreativeReview(int BasedOn, string? Reason);

/// <summary>POST /creatives/{id}/approve.</summary>
public sealed class ApproveCreative : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapPost("/{id:int}/approve", async (int id, CreativeReview review, ISender sender, CancellationToken ct) =>
                (await sender.Send(new ReviewCreativeCommand(id, review.BasedOn, true, null), ct)).ToOkResult())
            .RequirePermission(AdsPermissions.Approve)
            .WithName("Ads_ApproveCreative")
            .WithSummary("Approve a creative, so it can be shown (409 when it changed since you saw it).");
}

/// <summary>POST /creatives/{id}/reject.</summary>
public sealed class RejectCreative : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapPost("/{id:int}/reject", async (int id, CreativeReview review, ISender sender, CancellationToken ct) =>
                (await sender.Send(new ReviewCreativeCommand(id, review.BasedOn, false, review.Reason), ct)).ToOkResult())
            .RequirePermission(AdsPermissions.Approve)
            .WithName("Ads_RejectCreative")
            .WithSummary("Reject a creative.");
}

/// <summary>GET /changes?kind=&amp;entityId=: the history of advertisers, campaigns and creatives.</summary>
public sealed class ListChanges : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/", async (ISender sender, CancellationToken ct, string? kind = null, int? entityId = null, int page = 1, int pageSize = 20) =>
                (await sender.Send(new ListAdChangesQuery(kind, entityId, page, pageSize), ct)).ToOkResult())
            .RequirePermission(AdsPermissions.Campaigns, AdsPermissions.Approve)
            .WithName("Ads_ListCampaignChanges")
            .WithSummary("Who changed or reviewed advertisers, campaigns and creatives.");
}

/// <summary>
/// GET /campaigns/{id}/report?from=yyyy-MM-dd&amp;to=yyyy-MM-dd&amp;format=csv: what a campaign delivered per day and creative
/// (the last 30 days when no days are given, at most 366). <c>format=csv</c> answers the same table as a download.
/// </summary>
public sealed class GetCampaignReport : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/{id:int}/report", async (HttpContext http, int id, ISender sender, CancellationToken ct, string? from = null, string? to = null, string? format = null) =>
            {
                var result = await sender.Send(new GetCampaignReportQuery(id, from, to), ct);
                if (!result.IsSuccess) return (Microsoft.AspNetCore.Http.IResult)result.ToProblem();
                if (!string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase)) return Results.Json(result.Value);
                var report = result.Value;
                http.Response.Headers["X-Content-Type-Options"] = "nosniff";
                return Results.File(System.Text.Encoding.UTF8.GetBytes(HouseReports.Csv(report)), "text/csv; charset=utf-8",
                    $"campaign-{id}-report-{report.From}-{report.To}.csv");
            })
            .RequirePermission(AdsPermissions.Campaigns, AdsPermissions.Approve)
            .WithName("Ads_GetCampaignReport")
            .WithSummary("What a campaign delivered per day and creative: views, clicks, click rate, auctions won and lost, value (JSON, or a text/csv download with format=csv).")
            .Produces<CampaignReport>(); // with format=csv the same table is sent as text/csv (an attachment)
}
