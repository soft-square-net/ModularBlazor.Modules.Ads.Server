namespace ModularBlazor.Modules.Ads.Server.Core.Gam;

/// <summary>One run of the GAM floor sync (or a dry run): who, when, what it changed or would change, and problems.</summary>
public sealed class GamSyncRun : AggregateRoot<int>, ITenantOwned
{
    public const int SummaryMaxLength = 4000;

    private GamSyncRun() { } // EF Core

    public string TenantId { get; set; } = "";
    public string RunBy { get; private set; } = "";
    public DateTimeOffset RunAt { get; private set; }
    public bool DryRun { get; private set; }
    public bool Succeeded { get; private set; }

    /// <summary>The settings version the floors came from.</summary>
    public int SettingsVersion { get; private set; }

    public int Created { get; private set; }
    public int Updated { get; private set; }
    public int Unchanged { get; private set; }
    public int Deactivated { get; private set; }

    /// <summary>One line per change and per problem.</summary>
    public string Summary { get; private set; } = "";

    public static GamSyncRun Record(string runBy, DateTimeOffset at, bool dryRun, bool succeeded, int settingsVersion,
        int created, int updated, int unchanged, int deactivated, IEnumerable<string> lines)
    {
        var text = string.Join('\n', lines);
        if (text.Length > SummaryMaxLength) text = text[..(SummaryMaxLength - 1)] + "…";
        return new GamSyncRun
        {
            RunBy = runBy, RunAt = at, DryRun = dryRun, Succeeded = succeeded, SettingsVersion = settingsVersion,
            Created = created, Updated = updated, Unchanged = unchanged, Deactivated = deactivated, Summary = text
        };
    }
}

public sealed class LatestGamSyncRunSpec : SingleResultSpecification<GamSyncRun>
{
    public LatestGamSyncRunSpec() => Query.AsNoTracking().OrderByDescending(r => r.Id).Take(1); // ids grow with time
}
