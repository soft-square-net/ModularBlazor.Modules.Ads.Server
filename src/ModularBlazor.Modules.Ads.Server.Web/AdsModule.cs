using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Contracts;
using soft.square.net.WebApi.Contracts.Providers;
using ModularBlazor.Modules.Ads.Server.UseCases.Packs;
using ModularBlazor.Modules.Ads.Server.Web.Configurations;

namespace ModularBlazor.Modules.Ads.Server.Web;

/// <summary>
/// The module: its manifest (id, name, version, route prefix, default settings, permissions) and its services.
/// This is the composition root (the Ardalis template's Program.cs): the runtime creates it, reads the manifest and
/// calls <see cref="ConfigureServices"/> on the module's own container; the endpoints are in
/// <see cref="AdsRoutes"/>, mapped under <c>/api/ads</c>. Tenant data, schema "ads".
/// </summary>
public sealed class AdsModule : IRuntimeModule
{
    public ModuleManifest Manifest { get; } = new("ads", "Ads", "0.1.0", "ads")
    {
        Description = "Ads: notes per tenant (the template's example; replace with the module's own features).",
        DefaultSettings = new Dictionary<string, string?> { ["Ads:MaxPageSize"] = "100" },
        Permissions = AdsPermissions.All,
        // Integration event patterns this module handles: the host binds the module's queue to them at install.
        Subscriptions = AdsEvents.Subscriptions,
        // Live topic kinds (ads:note:{id}) and the permission a browser needs to subscribe to one.
        LiveTopics = AdsEvents.LiveTopicKinds,
        // Notes in configuration packs (the key is the module id); ServiceConfigs registers the contributor.
        Providers = [new ModuleProvider(ProviderContracts.ConfigurationPack, NotePackContributor.ModuleKey)]
    };

    public void ConfigureServices(IServiceCollection services, IConfiguration settings) => services.AddServiceConfigs(settings);
}
