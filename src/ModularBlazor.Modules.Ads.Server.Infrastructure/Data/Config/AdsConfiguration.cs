using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ModularBlazor.Modules.Ads.Server.Core.AdsOff;
using ModularBlazor.Modules.Ads.Server.Core.Gam;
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

/// <summary>Column sizes shared by the mappings.</summary>
public static class DataSchemaConstants
{
    /// <summary>A user id (the token's <c>sub</c>).</summary>
    public const int UserIdLength = 128;
}
