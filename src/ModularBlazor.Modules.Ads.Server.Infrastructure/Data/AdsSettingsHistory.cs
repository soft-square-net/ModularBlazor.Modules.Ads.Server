using Microsoft.EntityFrameworkCore;
using ModularBlazor.Modules.Ads.Server.UseCases.Settings;

namespace ModularBlazor.Modules.Ads.Server.Infrastructure.Data;

/// <summary><see cref="IAdsSettingsHistory"/> over <c>policy_versions</c>; a list reads only the summary columns.</summary>
public sealed class AdsSettingsHistory(AdsDbContext db) : IAdsSettingsHistory
{
    public async Task<AdsVersionPage> ListAsync(int page, int pageSize, CancellationToken ct)
    {
        var versions = db.PolicyVersions.AsNoTracking();
        var total = await versions.CountAsync(ct);
        var items = await versions.OrderByDescending(v => v.Number)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(v => new AdsVersionSummary(v.Number, v.SavedBy, v.SavedAt, v.Comment))
            .ToListAsync(ct);
        return new AdsVersionPage(items, page, pageSize, total);
    }

    public async Task<AdsSettingsDto?> GetAsync(int version, CancellationToken ct)
    {
        var found = await db.PolicyVersions.AsNoTracking().FirstOrDefaultAsync(v => v.Number == version, ct);
        return found is null ? null : new AdsSettingsDto(found.Number, false, found.SavedBy, found.SavedAt, found.Comment, found.Read());
    }
}
