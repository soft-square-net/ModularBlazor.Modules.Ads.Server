using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.Packs;
using ModularBlazor.Modules.Ads.Server.Infrastructure;
using ModularBlazor.Modules.Ads.Server.UseCases;
using ModularBlazor.Modules.Ads.Server.UseCases.Notes.Events;
using ModularBlazor.Modules.Ads.Server.UseCases.Packs;

namespace ModularBlazor.Modules.Ads.Server.Web.Configurations;

public static class ServiceConfigs
{
    /// <summary>
    /// Everything the module registers, in the module's own container (never the host's): settings, data access, any
    /// services the use cases share, and the mediator with every handler.
    /// </summary>
    public static IServiceCollection AddServiceConfigs(this IServiceCollection services, IConfiguration settings)
    {
        services.Configure<AdsOptions>(settings.GetSection("Ads"));
        services.AddInfrastructureServices();

        // Services shared by several use cases go here (AddScoped<...>()); Mediator handlers need no registration.

        // Integration event handlers, by event type pattern; the same patterns are the manifest's Subscriptions.
        services.AddIntegrationHandler<NoteEditedLiveHandler>(AdsEvents.AnyNoteEvent);

        // Configuration packs: this module's notes (the manifest declares the provider).
        services.AddScoped<IConfigurationPackContributor, NotePackContributor>();

        services.AddMediatorSourceGen();
        return services;
    }
}
