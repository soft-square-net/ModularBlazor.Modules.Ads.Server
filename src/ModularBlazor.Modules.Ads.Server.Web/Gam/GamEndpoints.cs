using ModularBlazor.Modules.Ads.Server.UseCases.Gam;

namespace ModularBlazor.Modules.Ads.Server.Web.Gam;

/// <summary>GET /gam/status: whether the host has the GAM key, the network, and the last sync.</summary>
public sealed class Status : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/status", async (ISender sender, CancellationToken ct) => (await sender.Send(new GetGamStatusQuery(), ct)).ToOkResult())
            .RequirePermission(AdsPermissions.Settings)
            .WithName("Ads_GetGamStatus")
            .WithSummary("The GAM floor sync: key configured, network, last run.");
}

/// <summary>POST /gam/sync?dryRun=true: sync the floor table to GAM's unified pricing rules (dry run: report only).</summary>
public sealed class Sync : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapPost("/sync", async (ISender sender, CancellationToken ct, bool dryRun = true) =>
                (await sender.Send(new SyncGamCommand(dryRun), ct)).ToOkResult())
            .RequirePermission(AdsPermissions.Settings)
            .WithName("Ads_SyncGam")
            .WithSummary("Sync the floors to GAM's unified pricing rules; dryRun (default) only reports the changes.");
}
