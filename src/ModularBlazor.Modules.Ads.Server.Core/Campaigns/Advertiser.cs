namespace ModularBlazor.Modules.Ads.Server.Core.Campaigns;

public static class AdvertiserStatuses
{
    public const string Active = "active";

    /// <summary>Its campaigns are not shown.</summary>
    public const string Paused = "paused";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { Active, Paused };
}

/// <summary>What an editor enters about an advertiser.</summary>
public sealed record AdvertiserData
{
    public string Name { get; init; } = "";
    public string? ContactName { get; init; }
    public string? ContactEmail { get; init; }
    public string? ContactPhone { get; init; }
    public string Status { get; init; } = AdvertiserStatuses.Active;

    public const int NameMaxLength = 120;
    public const int EmailMaxLength = 254;
    public const int PhoneMaxLength = 40;

    public AdvertiserData Normalized() => this with
    {
        Name = Name?.Trim() ?? "", ContactName = Text.OrNull(ContactName), ContactEmail = Text.OrNull(ContactEmail),
        ContactPhone = Text.OrNull(ContactPhone), Status = Status?.Trim() ?? ""
    };

    /// <summary>Every rule broken. Call on <see cref="Normalized"/> data.</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (Name.Length is 0 or > NameMaxLength) errors.Add($"The advertiser needs a name of at most {NameMaxLength} characters.");
        if (ContactName is { Length: > NameMaxLength }) errors.Add($"The contact's name is at most {NameMaxLength} characters.");
        if (ContactEmail is { } email && (email.Length > EmailMaxLength || email.IndexOf('@') <= 0 || email.EndsWith('@') || email.Any(char.IsWhiteSpace)))
            errors.Add("The contact's email address is not valid.");
        if (ContactPhone is { Length: > PhoneMaxLength }) errors.Add($"The contact's phone number is at most {PhoneMaxLength} characters.");
        if (!AdvertiserStatuses.All.Contains(Status)) errors.Add("An advertiser is active or paused.");
        return errors;
    }
}

/// <summary>Who buys (or is given) house campaigns. Never deleted: its campaigns and their history point at it.</summary>
public sealed class Advertiser : AggregateRoot<int>, ITenantOwned
{
    private Advertiser() { } // EF Core

    public string TenantId { get; set; } = "";

    /// <summary>One more on every save; a save based on an older one is refused.</summary>
    public int Version { get; private set; }

    public string Name { get; private set; } = "";
    public string? ContactName { get; private set; }
    public string? ContactEmail { get; private set; }
    public string? ContactPhone { get; private set; }
    public string Status { get; private set; } = AdvertiserStatuses.Active;
    public string UpdatedBy { get; private set; } = "";
    public DateTimeOffset UpdatedAt { get; private set; }

    public static Advertiser Create(AdvertiserData data, string by, DateTimeOffset now)
    {
        var advertiser = new Advertiser();
        advertiser.Change(data, by, now);
        return advertiser;
    }

    public void Change(AdvertiserData data, string by, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(by)) throw new DomainException("A change needs who made it.");
        var clean = data.Normalized();
        var problems = clean.Validate();
        if (problems.Count > 0) throw new DomainException(string.Join(" ", problems));
        (Name, ContactName, ContactEmail, ContactPhone, Status) = (clean.Name, clean.ContactName, clean.ContactEmail, clean.ContactPhone, clean.Status);
        (UpdatedBy, UpdatedAt) = (by, now);
        Version++;
    }

    public AdvertiserData Data() => new()
    {
        Name = Name, ContactName = ContactName, ContactEmail = ContactEmail, ContactPhone = ContactPhone, Status = Status
    };
}

public sealed class AdvertiserSearchSpec : Specification<Advertiser>
{
    public AdvertiserSearchSpec(string? text, int skip, int take, bool count = false)
    {
        Query.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(text))
        {
            var t = text.Trim();
            Query.Where(a => a.Name.Contains(t));
        }
        if (!count) Query.OrderBy(a => a.Name).ThenBy(a => a.Id).Skip(skip).Take(take);
    }
}

public sealed class AdvertisersByIdsSpec : Specification<Advertiser>
{
    public AdvertisersByIdsSpec(IReadOnlyCollection<int> ids) => Query.AsNoTracking().Where(a => ids.Contains(a.Id));
}

public sealed class AdvertiserByIdSpec : SingleResultSpecification<Advertiser>
{
    public AdvertiserByIdSpec(int id) => Query.Where(a => a.Id == id);
}

internal static class Text
{
    public static string? OrNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
