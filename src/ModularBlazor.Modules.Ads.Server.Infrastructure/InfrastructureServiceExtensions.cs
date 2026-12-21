using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Data;
using ModularBlazor.Modules.Ads.Server.Infrastructure.Data;
using ModularBlazor.Modules.Ads.Server.Infrastructure.Gam;
using ModularBlazor.Modules.Ads.Server.UseCases;
using ModularBlazor.Modules.Ads.Server.Infrastructure.House;
using ModularBlazor.Modules.Ads.Server.UseCases.Gam;
using ModularBlazor.Modules.Ads.Server.UseCases.House;
using ModularBlazor.Modules.Ads.Server.UseCases.Settings;

namespace ModularBlazor.Modules.Ads.Server.Infrastructure;

public static class InfrastructureServiceExtensions
{
    /// <summary>
    /// The module's data access, in the module's own container: the tenant DbContext (and through it the repositories
    /// of every aggregate root), the settings history, and the GAM pricing rules client. The service account key comes
    /// from <see cref="GamOptions.ServiceAccountJson"/> (host configuration only).
    /// </summary>
    public static IServiceCollection AddInfrastructureServices(this IServiceCollection services)
    {
        services.AddTenantDbContext<AdsDbContext>();
        services.AddScoped<IAdsSettingsHistory, AdsSettingsHistory>();

        services.AddSingleton(sp => new GoogleServiceAccount(sp.GetRequiredService<IOptions<AdsOptions>>().Value.Gam.ServiceAccountJson,
            sp.GetService<TimeProvider>() ?? TimeProvider.System));
        services.AddSingleton(_ => new HttpClient { Timeout = TimeSpan.FromSeconds(60) });
        services.AddScoped<IGamPricingRules>(sp => new GamRestPricingRules(sp.GetRequiredService<HttpClient>(),
            sp.GetRequiredService<GoogleServiceAccount>(), sp.GetRequiredService<IOptions<AdsOptions>>()));
        services.AddSingleton<IStoredPictures>(sp => new GatewayStoredPictures(new HttpClient { Timeout = TimeSpan.FromSeconds(60) },
            sp.GetRequiredService<IOptions<AdsOptions>>()));
        return services;
    }
}
