using Microsoft.EntityFrameworkCore.Design;
using soft.square.net.WebApi.Data;

namespace ModularBlazor.Modules.Ads.Server.Infrastructure.Data;

/// <summary>
/// Design time, one migration set per engine (Data/Migrations/&lt;Provider&gt;): add migrations with the platform's
/// src/WebApi/scripts/Add-Migration.ps1 -Project &lt;this project&gt; -Name &lt;Name&gt; -MigrationsDir Data/Migrations
/// -Namespace ModularBlazor.Modules.Ads.Server.Infrastructure.Data.Migrations (see the README).
/// </summary>
internal sealed class AdsDesignTimeFactory : IDesignTimeDbContextFactory<AdsDbContext>
{
    public AdsDbContext CreateDbContext(string[] args) =>
        new(TenantDbDesignTime.Options<AdsDbContext>(args), TenantDbDesignTime.Tenant);
}
