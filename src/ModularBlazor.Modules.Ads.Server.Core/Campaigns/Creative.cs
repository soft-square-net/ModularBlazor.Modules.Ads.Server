namespace ModularBlazor.Modules.Ads.Server.Core.Campaigns;

public static class CreativeKinds
{
    /// <summary>A picture or GIF of one size.</summary>
    public const string Image = "image";

    /// <summary>A title, a picture and the sponsor's name, drawn by the page.</summary>
    public const string Native = "native";
}

public static class CreativeStatuses
{
    public const string Draft = "draft";
    public const string Approved = "approved";
    public const string Rejected = "rejected";
}

/// <summary>What an editor enters about a creative.</summary>
public sealed record CreativeData
{
    public string Kind { get; init; } = CreativeKinds.Image;

    /// <summary>Image creatives: the size in CSS pixels.</summary>
    public int? Width { get; init; }
    public int? Height { get; init; }

    /// <summary>Native creatives.</summary>
    public string? Title { get; init; }
    public string? SponsorName { get; init; }

    /// <summary>The picture's text for those who do not see it (required for image creatives).</summary>
    public string? Alt { get; init; }

    /// <summary><c>https</c>, or the platform's public storage address.</summary>
    public string ImageUrl { get; init; } = "";

    /// <summary>The Storage file picked, when it was picked.</summary>
    public string? ImageFileId { get; init; }

    public string ClickUrl { get; init; } = "";

    public const int TitleMaxLength = 100;
    public const int SponsorMaxLength = 80;
    public const int AltMaxLength = 200;
    public const int FileIdMaxLength = 64;
    public const int MaxSide = 2000;

    public CreativeData Normalized() => this with
    {
        Kind = Kind?.Trim() ?? "", Title = Text.OrNull(Title), SponsorName = Text.OrNull(SponsorName), Alt = Text.OrNull(Alt),
        ImageUrl = ImageUrl?.Trim() ?? "", ImageFileId = Text.OrNull(ImageFileId), ClickUrl = ClickUrl?.Trim() ?? ""
    };

    /// <summary>Every rule broken. Call on <see cref="Normalized"/> data.</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (Kind == CreativeKinds.Image)
        {
            if (Width is not (>= 1 and <= MaxSide) || Height is not (>= 1 and <= MaxSide))
                errors.Add($"An image creative needs its width and height, 1 to {MaxSide}.");
            if (Alt is null) errors.Add("An image creative needs alternative text.");
            if (Title is not null || SponsorName is not null) errors.Add("A title and a sponsor's name belong to native creatives.");
        }
        else if (Kind == CreativeKinds.Native)
        {
            if (Title is null) errors.Add("A native creative needs a title.");
            if (SponsorName is null) errors.Add("A native creative needs the sponsor's name.");
            if (Width is not null || Height is not null) errors.Add("A native creative has no size.");
        }
        else errors.Add("A creative is an image or native.");

        if (Title is { Length: > TitleMaxLength }) errors.Add($"The title is at most {TitleMaxLength} characters.");
        if (SponsorName is { Length: > SponsorMaxLength }) errors.Add($"The sponsor's name is at most {SponsorMaxLength} characters.");
        if (Alt is { Length: > AltMaxLength }) errors.Add($"The alternative text is at most {AltMaxLength} characters.");
        if (ImageFileId is { Length: > FileIdMaxLength }) errors.Add("The file id is too long.");
        if (!AdAddresses.IsImage(ImageUrl))
            errors.Add($"The picture's address is https or {AdAddresses.PublicStoragePrefix}{{tenant}}/{{file}}/{{name}}.");
        if (!AdAddresses.IsHttps(ClickUrl)) errors.Add("The click address is a full https address.");
        return errors;
    }
}

/// <summary>
/// One ad of a campaign. Only an approved creative is shown; changing anything about it returns it to draft, so what
/// is shown is always what was approved.
/// </summary>
public sealed class Creative : AggregateRoot<int>, ITenantOwned
{
    public const int ReasonMaxLength = 300;

    private Creative() { } // EF Core

    public string TenantId { get; set; } = "";

    /// <summary>One more on every change and review; a review or edit based on an older one is refused.</summary>
    public int Version { get; private set; }

    public int CampaignId { get; private set; }
    public string Kind { get; private set; } = CreativeKinds.Image;
    public int? Width { get; private set; }
    public int? Height { get; private set; }
    public string? Title { get; private set; }
    public string? SponsorName { get; private set; }
    public string? Alt { get; private set; }
    public string ImageUrl { get; private set; } = "";
    public string? ImageFileId { get; private set; }
    public string ClickUrl { get; private set; } = "";
    public string Status { get; private set; } = CreativeStatuses.Draft;
    public string? RejectReason { get; private set; }
    public string? ReviewedBy { get; private set; }
    public DateTimeOffset? ReviewedAt { get; private set; }
    public string UpdatedBy { get; private set; } = "";
    public DateTimeOffset UpdatedAt { get; private set; }

    public CreativeData Data() => new()
    {
        Kind = Kind, Width = Width, Height = Height, Title = Title, SponsorName = SponsorName, Alt = Alt,
        ImageUrl = ImageUrl, ImageFileId = ImageFileId, ClickUrl = ClickUrl
    };

    public static Creative Create(int campaignId, CreativeData data, string by, DateTimeOffset now)
    {
        var creative = new Creative { CampaignId = campaignId };
        creative.Change(data, by, now);
        return creative;
    }

    /// <summary>False when nothing differs: the review then stands.</summary>
    public bool Change(CreativeData data, string by, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(by)) throw new DomainException("A change needs who made it.");
        var clean = data.Normalized();
        var problems = clean.Validate();
        if (problems.Count > 0) throw new DomainException(string.Join(" ", problems));
        if (Version > 0 && clean == Data()) return false;
        (Kind, Width, Height, Title, SponsorName, Alt) = (clean.Kind, clean.Width, clean.Height, clean.Title, clean.SponsorName, clean.Alt);
        (ImageUrl, ImageFileId, ClickUrl) = (clean.ImageUrl, clean.ImageFileId, clean.ClickUrl);
        (Status, RejectReason, ReviewedBy, ReviewedAt) = (CreativeStatuses.Draft, null, null, null);
        (UpdatedBy, UpdatedAt) = (by, now);
        Version++;
        return true;
    }

    public void Approve(string by, DateTimeOffset now) => Review(CreativeStatuses.Approved, null, by, now);

    public void Reject(string? reason, string by, DateTimeOffset now)
    {
        var note = Text.OrNull(reason);
        if (note is { Length: > ReasonMaxLength }) throw new DomainException($"The reason is at most {ReasonMaxLength} characters.");
        Review(CreativeStatuses.Rejected, note, by, now);
    }

    private void Review(string status, string? reason, string by, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(by)) throw new DomainException("A review needs who made it.");
        (Status, RejectReason, ReviewedBy, ReviewedAt) = (status, reason, by, now);
        Version++;
    }
}

public sealed class CreativeByIdSpec : SingleResultSpecification<Creative>
{
    public CreativeByIdSpec(int id) => Query.Where(c => c.Id == id);
}

public sealed class CreativesOfCampaignsSpec : Specification<Creative>
{
    public CreativesOfCampaignsSpec(IReadOnlyCollection<int> campaignIds) =>
        Query.AsNoTracking().Where(c => campaignIds.Contains(c.CampaignId)).OrderBy(c => c.Id);
}
