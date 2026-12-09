using ModularBlazor.Modules.Ads.Server.Core.Settings;
using ModularBlazor.Modules.Ads.Server.UseCases.Settings;

namespace ModularBlazor.Modules.Ads.Server.Web.Settings;

/// <summary>GET /settings: the current settings (version 0 = the starter settings, not saved yet).</summary>
public sealed class Get : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/", async (ISender sender, CancellationToken ct) => (await sender.Send(new GetAdsSettingsQuery(), ct)).ToOkResult())
            .RequirePermission(AdsPermissions.Settings)
            .WithName("Ads_GetSettings")
            .WithSummary("The tenant's current ads settings.");
}

/// <summary>PUT /settings: save the settings as the next version; <c>basedOn</c> is the version the editor opened.</summary>
public sealed class Save : IEndpoint
{
    public sealed record SettingsSave(int BasedOn, AdsSettings Settings, string? Comment);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapPut("/", async (SettingsSave save, ISender sender, CancellationToken ct) =>
                (await sender.Send(new SaveAdsSettingsCommand(save.BasedOn, save.Settings, save.Comment), ct)).ToOkResult())
            .RequirePermission(AdsPermissions.Settings)
            .WithName("Ads_SaveSettings")
            .WithSummary("Save the ads settings as a new version (409 when someone saved since).");
}

/// <summary>GET /settings/starter: the starter settings (the decided tiers, three slot types, low protective floors).</summary>
public sealed class Starter : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/starter", async (ISender sender, CancellationToken ct) => (await sender.Send(new GetAdsStarterQuery(), ct)).ToOkResult())
            .RequirePermission(AdsPermissions.Settings)
            .WithName("Ads_GetStarterSettings")
            .WithSummary("The starter ads settings, to begin from or reset to.");
}

/// <summary>GET /settings/versions: the change history, newest first.</summary>
public sealed class ListVersions : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/versions", async (ISender sender, CancellationToken ct, int page = 1, int pageSize = 20) =>
                (await sender.Send(new ListAdsVersionsQuery(page, pageSize), ct)).ToOkResult())
            .RequirePermission(AdsPermissions.Settings)
            .WithName("Ads_ListSettingsVersions")
            .WithSummary("Who changed the ads settings, and when.");
}

/// <summary>GET /settings/versions/{version}: one saved version.</summary>
public sealed class GetVersion : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/versions/{version:int}", async (int version, ISender sender, CancellationToken ct) =>
                (await sender.Send(new GetAdsVersionQuery(version), ct)).ToOkResult())
            .RequirePermission(AdsPermissions.Settings)
            .WithName("Ads_GetSettingsVersion")
            .WithSummary("One saved version of the ads settings.");
}
