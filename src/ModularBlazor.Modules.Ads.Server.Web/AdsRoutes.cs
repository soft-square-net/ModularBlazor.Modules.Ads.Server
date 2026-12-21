using Carter;
using AdsOff = ModularBlazor.Modules.Ads.Server.Web.AdsOff;
using Campaigns = ModularBlazor.Modules.Ads.Server.Web.Campaigns;
using Gam = ModularBlazor.Modules.Ads.Server.Web.Gam;
using Placement = ModularBlazor.Modules.Ads.Server.Web.Placement;
using Prebid = ModularBlazor.Modules.Ads.Server.Web.Prebid;
using Public = ModularBlazor.Modules.Ads.Server.Web.Public;
using Settings = ModularBlazor.Modules.Ads.Server.Web.Settings;

namespace ModularBlazor.Modules.Ads.Server.Web;

/// <summary>
/// The module's route table, and its only Carter module (mapped under <c>/api/ads</c>). Every endpoint is listed here
/// once, in the order of the OpenAPI document.
/// </summary>
public sealed class AdsRoutes : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        var settings = app.MapGroup("/settings").WithTags("Settings").AddEndpointFilter<AdsProblemsFilter>();
        Settings.Get.Map(settings);
        Settings.Save.Map(settings);
        Settings.Starter.Map(settings);
        Settings.ListVersions.Map(settings);
        Settings.GetVersion.Map(settings);

        // What an authoring tool (the Content Designer's Ad slots pane) needs to place slots in a design.
        var placement = app.MapGroup("/placement").WithTags("Placement").AddEndpointFilter<AdsProblemsFilter>();
        Placement.ListSlotTypes.Map(placement);

        var off = app.MapGroup("/ads-off").WithTags("AdsOff").AddEndpointFilter<AdsProblemsFilter>();
        AdsOff.List.Map(off);
        AdsOff.TurnOff.Map(off);
        AdsOff.TurnOn.Map(off);

        // House campaigns (G3): advertisers, campaigns, their creatives and the history of all three.
        var advertisers = app.MapGroup("/advertisers").WithTags("Campaigns").AddEndpointFilter<AdsProblemsFilter>();
        Campaigns.ListAdvertisers.Map(advertisers);
        Campaigns.CreateAdvertiser.Map(advertisers);
        Campaigns.UpdateAdvertiser.Map(advertisers);
        var campaigns = app.MapGroup("/campaigns").WithTags("Campaigns").AddEndpointFilter<AdsProblemsFilter>();
        Campaigns.ListCampaigns.Map(campaigns);
        Campaigns.GetCampaignOptions.Map(campaigns);
        Campaigns.GetCampaign.Map(campaigns);
        Campaigns.CreateCampaign.Map(campaigns);
        Campaigns.UpdateCampaign.Map(campaigns);
        Campaigns.GetCampaignReport.Map(campaigns);
        Campaigns.CreateCreative.Map(campaigns);
        var creatives = app.MapGroup("/creatives").WithTags("Campaigns").AddEndpointFilter<AdsProblemsFilter>();
        Campaigns.UpdateCreative.Map(creatives);
        Campaigns.ApproveCreative.Map(creatives);
        Campaigns.RejectCreative.Map(creatives);
        var changes = app.MapGroup("/changes").WithTags("Campaigns").AddEndpointFilter<AdsProblemsFilter>();
        Campaigns.ListChanges.Map(changes);

        var gam = app.MapGroup("/gam").WithTags("Gam").AddEndpointFilter<AdsProblemsFilter>();
        Gam.Status.Map(gam);
        Gam.Sync.Map(gam);

        // Anonymous answers Site reads (the tenant from the host name or X-Tenant).
        var pub = app.MapGroup("/public").WithTags("Public").AddEndpointFilter<AdsProblemsFilter>();
        Public.GetPage.Map(pub);
        Public.GetAdsTxt.Map(pub);
        Prebid.GetFloors.Map(pub);
        Prebid.GetCurrencyFile.Map(pub);
        Prebid.PostAnalytics.Map(pub);
        Public.PostHouse.Map(pub);
        Public.PostHouseEvents.Map(pub);
        Public.GetHouseMedia.Map(pub);
        Public.GetVideoPlan.Map(pub);
        Public.PostVideoEvents.Map(pub);

        // Header bidding: the plan and measurement for admins; the stored requests for our Prebid Server (token).
        var prebid = app.MapGroup("/prebid").WithTags("Prebid").AddEndpointFilter<AdsProblemsFilter>();
        Prebid.GetLineItemPlan.Map(prebid);
        Prebid.GetMeasurement.Map(prebid);
        var pbs = app.MapGroup("/internal/pbs").WithTags("Pbs").AddEndpointFilter<AdsProblemsFilter>();
        Prebid.GetPbsStored.Map(pbs);
    }
}
