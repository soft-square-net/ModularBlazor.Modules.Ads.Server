using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ModularBlazor.Modules.Ads.Server.Infrastructure;
using ModularBlazor.Modules.Ads.Server.UseCases;
using ModularBlazor.Modules.Ads.Server.UseCases.Prebid;
using ModularBlazor.Modules.Ads.Server.UseCases.Settings;
using ModularBlazor.Modules.Ads.Server.Web.Prebid;

namespace ModularBlazor.Modules.Ads.Server.Web.Configurations;

public static class ServiceConfigs
{
    /// <summary>Everything the module registers, in its own container: settings, data access, shared services, mediator.</summary>
    public static IServiceCollection AddServiceConfigs(this IServiceCollection services, IConfiguration settings)
    {
        services.Configure<AdsOptions>(settings.GetSection("Ads"));
        services.AddInfrastructureServices();
        services.AddScoped<AdsSettingsReader>();
        services.AddScoped<ModularBlazor.Modules.Ads.Server.UseCases.House.HouseCatalog>();
        services.AddHttpContextAccessor();
        services.AddScoped<IRequestHeaders, HttpRequestHeaders>();
        services.AddMediatorSourceGen();
        return services;
    }
}
