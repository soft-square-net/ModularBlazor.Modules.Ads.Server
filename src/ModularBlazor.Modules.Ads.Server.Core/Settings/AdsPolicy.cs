namespace ModularBlazor.Modules.Ads.Server.Core.Settings;

/// <summary>
/// A tenant's ads settings: the current version, and every version saved before it (<see cref="AdsPolicyVersion"/>,
/// written once, never changed), so the history says who changed what and when (the audit log). One per tenant.
/// <para>Saved with its newest version only; <see cref="Version"/> is a concurrency token, so two saves based on the
/// same version cannot both win.</para>
/// </summary>
public sealed class AdsPolicy : AggregateRoot<int>, ITenantOwned
{
    public const int CommentMaxLength = 500;

    private readonly List<AdsPolicyVersion> _versions = [];

    private AdsPolicy() { } // EF Core

    public string TenantId { get; set; } = "";

    /// <summary>The current version's number: 1 for the first save, one more for each save after it.</summary>
    public int Version { get; private set; }

    /// <summary>The current settings, as JSON (<see cref="AdsSettingsJson"/>).</summary>
    public string Document { get; private set; } = "";

    public string UpdatedBy { get; private set; } = "";
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>The versions added since the policy was loaded.</summary>
    public IReadOnlyCollection<AdsPolicyVersion> Versions => _versions.AsReadOnly();

    public static AdsPolicy Create(AdsSettings settings, string savedBy, DateTimeOffset now, string? comment)
    {
        var created = new AdsPolicy();
        created.Save(0, settings, savedBy, now, comment);
        return created;
    }

    /// <summary>
    /// Saves <paramref name="settings"/> as the next version. <paramref name="basedOn"/> is the version the editor
    /// read; when another save came first, this one is refused so it cannot undo it.
    /// </summary>
    public AdsPolicyVersion Save(int basedOn, AdsSettings settings, string savedBy, DateTimeOffset now, string? comment)
    {
        if (string.IsNullOrWhiteSpace(savedBy)) throw new DomainException("A settings version needs who saved it.");
        if (basedOn != Version)
            throw new DomainException($"The ads settings changed since you opened them (you had version {basedOn}, they are now {Version}). Reload and make your change again.");
        var problems = settings.Validate();
        if (problems.Count > 0) throw new DomainException(string.Join(" ", problems));
        var note = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim();
        if (note is { Length: > CommentMaxLength }) throw new DomainException($"The comment is at most {CommentMaxLength} characters.");

        Version++;
        Document = AdsSettingsJson.Write(settings);
        UpdatedBy = savedBy;
        UpdatedAt = now;
        var version = new AdsPolicyVersion(Version, Document, savedBy, now, note);
        _versions.Add(version);
        return version;
    }

    public AdsSettings Read() => AdsSettingsJson.Read(Document);
}

/// <summary>One saved version of a tenant's ads settings. Written once, never changed.</summary>
public sealed class AdsPolicyVersion : EntityBase<int>, ITenantOwned
{
    private AdsPolicyVersion() { } // EF Core

    internal AdsPolicyVersion(int number, string document, string savedBy, DateTimeOffset savedAt, string? comment)
    {
        Number = number;
        Document = document;
        SavedBy = savedBy;
        SavedAt = savedAt;
        Comment = comment;
    }

    public string TenantId { get; set; } = "";
    public int PolicyId { get; private set; }
    public int Number { get; private set; }
    public string Document { get; private set; } = "";
    public string SavedBy { get; private set; } = "";
    public DateTimeOffset SavedAt { get; private set; }
    public string? Comment { get; private set; }

    public AdsSettings Read() => AdsSettingsJson.Read(Document);
}

public sealed class CurrentAdsPolicySpec : SingleResultSpecification<AdsPolicy>
{
    public CurrentAdsPolicySpec() => Query.AsNoTracking();
}

public sealed class TrackedAdsPolicySpec : SingleResultSpecification<AdsPolicy>
{
}
