using ModularBlazor.Modules.Ads.Server.Core.Settings;

namespace ModularBlazor.Modules.Ads.Server.UseCases.Settings;

/// <summary>A settings version as the API shows it. <see cref="Version"/> 0 with <see cref="Starter"/>: never saved.</summary>
public sealed record AdsSettingsDto(int Version, bool Starter, string? SavedBy, DateTimeOffset? SavedAt, string? Comment, AdsSettings Settings);

public sealed record AdsVersionSummary(int Version, string SavedBy, DateTimeOffset SavedAt, string? Comment);

public sealed record AdsVersionPage(IReadOnlyList<AdsVersionSummary> Items, int Page, int PageSize, int Total);

/// <summary>The settings history, read without loading the aggregate (Infrastructure).</summary>
public interface IAdsSettingsHistory
{
    Task<AdsVersionPage> ListAsync(int page, int pageSize, CancellationToken ct);
    Task<AdsSettingsDto?> GetAsync(int version, CancellationToken ct);
}

/// <summary>The tenant's current settings; the starter settings (version 0) until the first save.</summary>
public sealed class AdsSettingsReader(IReadRepository<AdsPolicy> policies)
{
    public async Task<AdsSettingsDto> CurrentAsync(CancellationToken ct)
    {
        var policy = await policies.FirstOrDefaultAsync(new CurrentAdsPolicySpec(), ct);
        return policy is null
            ? new AdsSettingsDto(0, true, null, null, null, AdsSettings.Starter())
            : new AdsSettingsDto(policy.Version, false, policy.UpdatedBy, policy.UpdatedAt, null, policy.Read());
    }
}
