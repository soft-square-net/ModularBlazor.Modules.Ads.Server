using System.Reflection;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Data;
using ModularBlazor.Modules.Ads.Server.Core.AdsOff;
using ModularBlazor.Modules.Ads.Server.Core.Campaigns;
using ModularBlazor.Modules.Ads.Server.Core.Gam;
using ModularBlazor.Modules.Ads.Server.Core.House;
using ModularBlazor.Modules.Ads.Server.Core.Settings;
using ModularBlazor.Modules.Ads.Server.Core.Stats;

namespace ModularBlazor.Modules.Ads.Server.Infrastructure.Data;

/// <summary>
/// The module's tenant data: schema "ads" in each tenant's database (table prefix on engines without schemas).
/// The platform's <see cref="TenantDbContext"/> adds the tenant filter on every <c>ITenantOwned</c> entity, stamps the
/// tenant on save and dispatches domain events. The entity mappings are the <c>IEntityTypeConfiguration</c> classes in
/// <c>Data/Config</c>; the migrations, one set per engine, are in <c>Data/Migrations/&lt;Provider&gt;</c>.
/// </summary>
public sealed class AdsDbContext(DbContextOptions<AdsDbContext> options, ITenantContext tenant) : TenantDbContext(options, tenant)
{
    protected override string Schema => "ads";

    public DbSet<AdsPolicy> Policies => Set<AdsPolicy>();
    public DbSet<AdsPolicyVersion> PolicyVersions => Set<AdsPolicyVersion>();
    public DbSet<AdsOffPost> AdsOffPosts => Set<AdsOffPost>();
    public DbSet<GamSyncRun> GamSyncRuns => Set<GamSyncRun>();
    public DbSet<BidStat> BidStats => Set<BidStat>();
    public DbSet<Advertiser> Advertisers => Set<Advertiser>();
    public DbSet<Campaign> Campaigns => Set<Campaign>();
    public DbSet<Creative> Creatives => Set<Creative>();
    public DbSet<BookingLedger> BookingLedgers => Set<BookingLedger>();
    public DbSet<HouseStat> HouseStats => Set<HouseStat>();
    public DbSet<AdChange> Changes => Set<AdChange>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());
        // The settings are unbounded JSON; Oracle maps an unbounded string to NVARCHAR2(2000), too small for real settings, so CLOBs there.
        if (DatabaseProviderAdapter.ForEfProvider(Database.ProviderName)?.Provider == DatabaseProvider.Oracle)
        {
            modelBuilder.Entity<AdsPolicy>().Property(p => p.Document).HasColumnType("NCLOB");
            modelBuilder.Entity<AdsPolicyVersion>().Property(v => v.Document).HasColumnType("NCLOB");
        }
    }
}
