namespace ModularBlazor.Modules.Ads.Server.Core.AdsOff;

/// <summary>A post shown without ads (sensitive news, an obituary, a sponsor's own story), by its public id.</summary>
public sealed class AdsOffPost : AggregateRoot<int>, ITenantOwned
{
    public const int PublicIdMaxLength = 64;
    public const int ReasonMaxLength = 300;

    private AdsOffPost() { } // EF Core

    public string TenantId { get; set; } = "";
    public string PublicId { get; private set; } = "";
    public string? Reason { get; private set; }
    public string SetBy { get; private set; } = "";
    public DateTimeOffset SetAt { get; private set; }

    public static AdsOffPost Create(string publicId, string? reason, string setBy, DateTimeOffset now)
    {
        var id = publicId?.Trim() ?? "";
        if (id.Length is 0 or > PublicIdMaxLength || id.Any(char.IsWhiteSpace))
            throw new DomainException($"A post's public id is 1–{PublicIdMaxLength} characters without spaces.");
        if (string.IsNullOrWhiteSpace(setBy)) throw new DomainException("Turning ads off needs who did it.");
        var note = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (note is { Length: > ReasonMaxLength }) throw new DomainException($"The reason is at most {ReasonMaxLength} characters.");
        return new AdsOffPost { PublicId = id, Reason = note, SetBy = setBy, SetAt = now };
    }
}

public sealed class AdsOffByPublicIdSpec : SingleResultSpecification<AdsOffPost>
{
    public AdsOffByPublicIdSpec(string publicId) => Query.Where(p => p.PublicId == publicId);
}

public sealed class AdsOffSearchSpec : Specification<AdsOffPost>
{
    public AdsOffSearchSpec(string? text, int skip, int take, bool count = false)
    {
        Query.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(text))
        {
            var t = text.Trim();
            Query.Where(p => p.PublicId.Contains(t) || (p.Reason != null && p.Reason.Contains(t)));
        }
        if (!count) Query.OrderByDescending(p => p.Id).Skip(skip).Take(take); // newest first: ids grow with time
    }
}
