namespace ModularBlazor.Modules.Ads.Server.Core.Campaigns;

public static class ChangeKinds
{
    public const string Advertiser = "advertiser";
    public const string Campaign = "campaign";
    public const string Creative = "creative";
}

public static class ChangeActions
{
    public const string Created = "created";
    public const string Changed = "changed";
    public const string Approved = "approved";
    public const string Rejected = "rejected";
}

/// <summary>The history of advertisers, campaigns and creatives: who did what and when, with what it looked like after. Written once.</summary>
public sealed class AdChange : AggregateRoot<int>, ITenantOwned
{
    public const int NameMaxLength = 200;

    private AdChange() { } // EF Core

    public AdChange(string kind, int entityId, string action, string name, string document, string by, DateTimeOffset at)
    {
        (Kind, EntityId, Action, Document, By, At) = (kind, entityId, action, document, by, at);
        Name = name.Length > NameMaxLength ? name[..NameMaxLength] : name;
    }

    public string TenantId { get; set; } = "";
    public string Kind { get; private set; } = "";
    public int EntityId { get; private set; }
    public string Action { get; private set; } = "";

    /// <summary>What it was called then.</summary>
    public string Name { get; private set; } = "";

    /// <summary>Its data after the change, as JSON.</summary>
    public string Document { get; private set; } = "";

    public string By { get; private set; } = "";
    public DateTimeOffset At { get; private set; }
}

public sealed class AdChangesSpec : Specification<AdChange>
{
    public AdChangesSpec(string? kind, int? entityId, int skip, int take, bool count = false)
    {
        Query.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(kind)) Query.Where(c => c.Kind == kind);
        if (entityId is { } id) Query.Where(c => c.EntityId == id);
        if (!count) Query.OrderByDescending(c => c.Id).Skip(skip).Take(take);
    }
}
