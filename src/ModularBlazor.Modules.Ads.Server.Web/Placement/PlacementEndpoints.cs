using ModularBlazor.Modules.Ads.Server.UseCases.Placement;

namespace ModularBlazor.Modules.Ads.Server.Web.Placement;

/// <summary>
/// GET /placement/slot-types: the slot types a design can place and the policy limits. For the Ad slots pane and the
/// block's editor in the Content Designer: <c>ads.place</c> (a designer) or <c>ads.settings</c> (an admin).
/// </summary>
public sealed class ListSlotTypes : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/slot-types", async (ISender sender, CancellationToken ct) =>
                (await sender.Send(new ListPlacementSlotTypesQuery(), ct)).ToOkResult())
            .RequirePermission(AdsPermissions.Place, AdsPermissions.Settings)
            .WithName("Ads_ListPlacementSlotTypes")
            .WithSummary("The slot types a design can place (code, kind, sizes, reserved space) and the placement limits.");
}
