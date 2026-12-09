using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Contracts;
using ModularBlazor.Modules.Ads.Server.Web.Configurations;

namespace ModularBlazor.Modules.Ads.Server.Web;

/// <summary>
/// The Ads Server module: per-tenant ads settings (GAM, AdSense, consent, slots, sections, country tiers, floors),
/// posts without ads, the public page config and ads.txt Site reads, and the floor sync to GAM. Endpoints under
/// <c>/api/ads</c>; tenant data, schema "ads".
/// </summary>
public sealed class AdsModule : IRuntimeModule
{
    public ModuleManifest Manifest { get; } = new("ads", "Ads Server", "0.1.0", "ads")
    {
        Description = "Display ads from Google Ad Manager on the public sites: slots, sections, country tiers, floors synced to GAM, ads.txt.",
        // The GAM key is not a default setting: it comes only from the host's configuration (Modules:Settings:ads:...).
        DefaultSettings = new Dictionary<string, string?> { ["Ads:MaxPageSize"] = "100" },
        Permissions = AdsPermissions.All
    };

    public void ConfigureServices(IServiceCollection services, IConfiguration settings) => services.AddServiceConfigs(settings);
}
