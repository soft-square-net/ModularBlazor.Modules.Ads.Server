using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ModularBlazor.Modules.Ads.Server.Core.AdsOff;
using ModularBlazor.Modules.Ads.Server.Core.Campaigns;
using ModularBlazor.Modules.Ads.Server.Core.Gam;
using ModularBlazor.Modules.Ads.Server.Core.House;
using ModularBlazor.Modules.Ads.Server.Core.Settings;
using ModularBlazor.Modules.Ads.Server.Core.Stats;

namespace ModularBlazor.Modules.Ads.Server.Infrastructure.Data.Config;

/// <summary>
/// <c>policies</c>: one row per tenant, the current settings. <c>policy_versions</c>: every saved version, written once.
/// The settings are JSON text (unbounded), read and written whole.
/// </summary>
public sealed class AdsPolicyConfiguration : IEntityTypeConfiguration<AdsPolicy>
{
    public void Configure(EntityTypeBuilder<AdsPolicy> policy)
    {
        policy.ToTable("policies");
        policy.HasIndex(p => p.TenantId).IsUnique();
        policy.Property(p => p.Version).IsConcurrencyToken();
        policy.Property(p => p.Document).IsRequired();
        policy.Property(p => p.UpdatedBy).HasMaxLength(DataSchemaConstants.UserIdLength);
        policy.Ignore(p => p.Versions);
        policy.HasMany<AdsPolicyVersion>("_versions").WithOne().HasForeignKey(v => v.PolicyId).OnDelete(DeleteBehavior.Cascade);
        policy.Navigation("_versions").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public sealed class AdsPolicyVersionConfiguration : IEntityTypeConfiguration<AdsPolicyVersion>
{
    public void Configure(EntityTypeBuilder<AdsPolicyVersion> version)
    {
        version.ToTable("policy_versions");
        version.HasIndex(v => new { v.TenantId, v.Number }).IsUnique();
        version.Property(v => v.Document).IsRequired();
        version.Property(v => v.SavedBy).HasMaxLength(DataSchemaConstants.UserIdLength);
        version.Property(v => v.Comment).HasMaxLength(AdsPolicy.CommentMaxLength);
    }
}

/// <summary><c>ads_off_posts</c>: posts shown without ads, one row per post.</summary>
public sealed class AdsOffPostConfiguration : IEntityTypeConfiguration<AdsOffPost>
{
    public void Configure(EntityTypeBuilder<AdsOffPost> post)
    {
        post.ToTable("ads_off_posts");
        post.HasIndex(p => new { p.TenantId, p.PublicId }).IsUnique();
        post.Property(p => p.PublicId).HasMaxLength(AdsOffPost.PublicIdMaxLength);
        post.Property(p => p.Reason).HasMaxLength(AdsOffPost.ReasonMaxLength);
        post.Property(p => p.SetBy).HasMaxLength(DataSchemaConstants.UserIdLength);
    }
}

/// <summary><c>gam_sync_runs</c>: each GAM floor sync and dry run.</summary>
public sealed class GamSyncRunConfiguration : IEntityTypeConfiguration<GamSyncRun>
{
    public void Configure(EntityTypeBuilder<GamSyncRun> run)
    {
        run.ToTable("gam_sync_runs");
        run.HasIndex(r => new { r.TenantId, r.RunAt });
        run.Property(r => r.RunBy).HasMaxLength(DataSchemaConstants.UserIdLength);
        run.Property(r => r.Summary).HasMaxLength(GamSyncRun.SummaryMaxLength);
    }
}

/// <summary><c>bid_stats</c>: the header-bidding counters, one row per day, tier, bidder, slot type, size, outcome and CPM bucket.</summary>
public sealed class BidStatConfiguration : IEntityTypeConfiguration<BidStat>
{
    public void Configure(EntityTypeBuilder<BidStat> stat)
    {
        stat.ToTable("bid_stats");
        stat.HasIndex(s => new { s.TenantId, s.Day, s.Tier, s.Bidder, s.SlotType, s.Size, s.Outcome, s.CpmBucket, s.Reason, s.DealId }).IsUnique();
        stat.Property(s => s.Tier).HasMaxLength(40);
        stat.Property(s => s.Bidder).HasMaxLength(40);
        stat.Property(s => s.SlotType).HasMaxLength(40);
        stat.Property(s => s.Size).HasMaxLength(12);
        stat.Property(s => s.Outcome).HasMaxLength(12);
        stat.Property(s => s.Reason).HasMaxLength(12).HasDefaultValue("");
        stat.Property(s => s.DealId).HasMaxLength(64).HasDefaultValue("");
        stat.Property(s => s.CpmBucket).HasPrecision(9, 2);
        stat.Property(s => s.Estimated).HasPrecision(18, 2);
    }
}

/// <summary><c>advertisers</c>: who house campaigns are for.</summary>
public sealed class AdvertiserConfiguration : IEntityTypeConfiguration<Advertiser>
{
    public void Configure(EntityTypeBuilder<Advertiser> advertiser)
    {
        advertiser.ToTable("advertisers");
        advertiser.HasIndex(a => new { a.TenantId, a.Name });
        advertiser.Property(a => a.Version).IsConcurrencyToken();
        advertiser.Property(a => a.Name).HasMaxLength(AdvertiserData.NameMaxLength);
        advertiser.Property(a => a.ContactName).HasMaxLength(AdvertiserData.NameMaxLength);
        advertiser.Property(a => a.ContactEmail).HasMaxLength(AdvertiserData.EmailMaxLength);
        advertiser.Property(a => a.ContactPhone).HasMaxLength(AdvertiserData.PhoneMaxLength);
        advertiser.Property(a => a.Status).HasMaxLength(12);
        advertiser.Property(a => a.UpdatedBy).HasMaxLength(DataSchemaConstants.UserIdLength);
    }
}

/// <summary><c>campaigns</c>: house campaigns; the dates are numbers (yyyyMMdd), prices and targeting JSON text.</summary>
public sealed class CampaignConfiguration : IEntityTypeConfiguration<Campaign>
{
    public void Configure(EntityTypeBuilder<Campaign> campaign)
    {
        campaign.ToTable("campaigns");
        campaign.HasIndex(c => new { c.TenantId, c.Pricing, c.ToDay });
        campaign.HasIndex(c => c.AdvertiserId);
        campaign.HasOne<Advertiser>().WithMany().HasForeignKey(c => c.AdvertiserId).OnDelete(DeleteBehavior.Restrict);
        campaign.Property(c => c.Version).IsConcurrencyToken();
        campaign.Property(c => c.Name).HasMaxLength(CampaignData.NameMaxLength);
        campaign.Property(c => c.Pricing).HasMaxLength(12);
        campaign.Property(c => c.Status).HasMaxLength(12);
        campaign.Property(c => c.FlatPrice).HasPrecision(18, 3);
        campaign.Property(c => c.FlatCurrency).HasMaxLength(3);
        campaign.Property(c => c.Terms).IsRequired().HasMaxLength(DataSchemaConstants.LongJsonLength);
        campaign.Property(c => c.UpdatedBy).HasMaxLength(DataSchemaConstants.UserIdLength);
    }
}

/// <summary><c>creatives</c>: the ads of a campaign and their review.</summary>
public sealed class CreativeConfiguration : IEntityTypeConfiguration<Creative>
{
    public void Configure(EntityTypeBuilder<Creative> creative)
    {
        creative.ToTable("creatives");
        creative.HasIndex(c => new { c.TenantId, c.CampaignId });
        creative.HasIndex(c => c.CampaignId);
        creative.HasOne<Campaign>().WithMany().HasForeignKey(c => c.CampaignId).OnDelete(DeleteBehavior.Cascade);
        creative.Property(c => c.Version).IsConcurrencyToken();
        creative.Property(c => c.Kind).HasMaxLength(12);
        creative.Property(c => c.Title).HasMaxLength(CreativeData.TitleMaxLength);
        creative.Property(c => c.SponsorName).HasMaxLength(CreativeData.SponsorMaxLength);
        creative.Property(c => c.Alt).HasMaxLength(CreativeData.AltMaxLength);
        creative.Property(c => c.ImageUrl).HasMaxLength(AdAddresses.MaxLength);
        creative.Property(c => c.ImageFileId).HasMaxLength(CreativeData.FileIdMaxLength);
        creative.Property(c => c.ClickUrl).HasMaxLength(AdAddresses.MaxLength);
        creative.Property(c => c.Status).HasMaxLength(12);
        creative.Property(c => c.RejectReason).HasMaxLength(Creative.ReasonMaxLength);
        creative.Property(c => c.ReviewedBy).HasMaxLength(DataSchemaConstants.UserIdLength);
        creative.Property(c => c.UpdatedBy).HasMaxLength(DataSchemaConstants.UserIdLength);
    }
}

/// <summary><c>booking_ledgers</c>: one row per tenant that makes two sponsorship saves at once collide.</summary>
public sealed class BookingLedgerConfiguration : IEntityTypeConfiguration<BookingLedger>
{
    public void Configure(EntityTypeBuilder<BookingLedger> ledger)
    {
        ledger.ToTable("booking_ledgers");
        ledger.HasIndex(l => l.TenantId).IsUnique();
        ledger.Property(l => l.Version).IsConcurrencyToken();
    }
}

/// <summary><c>changes</c>: the history of advertisers, campaigns and creatives.</summary>
public sealed class AdChangeConfiguration : IEntityTypeConfiguration<AdChange>
{
    public void Configure(EntityTypeBuilder<AdChange> change)
    {
        change.ToTable("changes");
        change.HasIndex(c => new { c.TenantId, c.Kind, c.EntityId });
        change.Property(c => c.Kind).HasMaxLength(12);
        change.Property(c => c.Action).HasMaxLength(12);
        change.Property(c => c.Name).HasMaxLength(AdChange.NameMaxLength);
        change.Property(c => c.Document).IsRequired().HasMaxLength(DataSchemaConstants.LongJsonLength);
        change.Property(c => c.By).HasMaxLength(DataSchemaConstants.UserIdLength);
    }
}

/// <summary><c>house_stats</c>: the house ad counters, one row per day, campaign, creative, tier and slot type. No viewer data.</summary>
public sealed class HouseStatConfiguration : IEntityTypeConfiguration<HouseStat>
{
    public void Configure(EntityTypeBuilder<HouseStat> stat)
    {
        stat.ToTable("house_stats");
        stat.HasIndex(s => new { s.TenantId, s.Day, s.CampaignId, s.CreativeId, s.Tier, s.Slot }).IsUnique();
        stat.HasIndex(s => new { s.TenantId, s.CampaignId });
        stat.Property(s => s.Tier).HasMaxLength(40);
        stat.Property(s => s.Slot).HasMaxLength(HouseStat.SlotMaxLength);
    }
}

/// <summary>Column sizes shared by the mappings.</summary>
public static class DataSchemaConstants
{
    /// <summary>A user id (the token's <c>sub</c>).</summary>
    public const int UserIdLength = 128;

    /// <summary>Room for a JSON document: long enough that every engine picks its large text type (Oracle would otherwise stop at 2000).</summary>
    public const int LongJsonLength = 100_000;
}
