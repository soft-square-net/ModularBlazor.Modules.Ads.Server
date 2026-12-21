using ModularBlazor.Modules.Ads.Server.Core.Campaigns;

namespace ModularBlazor.Modules.Ads.Server.UseCases.Campaigns;

public sealed record CreativeDto(int Id, int Version, int CampaignId, CreativeData Creative, string Status, string? RejectReason,
    string? ReviewedBy, DateTimeOffset? ReviewedAt, string UpdatedBy, DateTimeOffset UpdatedAt)
{
    public static CreativeDto From(Creative c) =>
        new(c.Id, c.Version, c.CampaignId, c.Data(), c.Status, c.RejectReason, c.ReviewedBy, c.ReviewedAt, c.UpdatedBy, c.UpdatedAt);
}

public sealed record CreateCreativeCommand(int CampaignId, CreativeData Creative) : ICommand<Result<CreativeDto>>;

/// <summary>Any change returns the creative to draft. <paramref name="BasedOn"/> is the version the editor opened.</summary>
public sealed record UpdateCreativeCommand(int Id, int BasedOn, CreativeData Creative) : ICommand<Result<CreativeDto>>;

/// <summary>
/// Approve or reject a creative. <paramref name="BasedOn"/> is the version the reviewer saw: when it was edited since,
/// the review is refused (409), so nothing is approved unseen.
/// </summary>
public sealed record ReviewCreativeCommand(int Id, int BasedOn, bool Approve, string? Reason) : ICommand<Result<CreativeDto>>;

public sealed class CreativeHandlers(IRepository<Creative> creatives, IRepository<Campaign> campaigns, IRepository<AdChange> changes,
    IAccessScopes access, TimeProvider clock) :
    ICommandHandler<CreateCreativeCommand, Result<CreativeDto>>,
    ICommandHandler<UpdateCreativeCommand, Result<CreativeDto>>,
    ICommandHandler<ReviewCreativeCommand, Result<CreativeDto>>
{
    public async ValueTask<Result<CreativeDto>> Handle(CreateCreativeCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 } me) return Result<CreativeDto>.Unauthorized(Campaigning.SignIn);
        if (command.Creative is null) return Result<CreativeDto>.Invalid(new ValidationError("Send the creative."));
        var data = command.Creative.Normalized();
        var problems = data.Validate();
        if (problems.Count > 0) return Campaigning.Invalid<CreativeDto>(problems);
        if (await campaigns.FirstOrDefaultAsync(new CampaignByIdSpec(command.CampaignId), ct) is null)
            return Result<CreativeDto>.NotFound($"There is no campaign {command.CampaignId}.");
        var now = clock.GetUtcNow();
        var creative = Creative.Create(command.CampaignId, data, me, now);
        await creatives.AddAsync(creative, ct);
        await changes.AddAsync(Record(creative, ChangeActions.Created, me, now), ct);
        return CreativeDto.From(creative);
    }

    public async ValueTask<Result<CreativeDto>> Handle(UpdateCreativeCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 } me) return Result<CreativeDto>.Unauthorized(Campaigning.SignIn);
        if (command.Creative is null) return Result<CreativeDto>.Invalid(new ValidationError("Send the creative."));
        var data = command.Creative.Normalized();
        var problems = data.Validate();
        if (problems.Count > 0) return Campaigning.Invalid<CreativeDto>(problems);
        var creative = await creatives.FirstOrDefaultAsync(new CreativeByIdSpec(command.Id), ct);
        if (creative is null) return Result<CreativeDto>.NotFound($"There is no creative {command.Id}.");
        if (creative.Version != command.BasedOn) return Result<CreativeDto>.Conflict(Campaigning.Stale("creative"));
        var now = clock.GetUtcNow();
        if (!creative.Change(data, me, now)) return CreativeDto.From(creative);
        await changes.AddAsync(Record(creative, ChangeActions.Changed, me, now), ct);
        await creatives.UpdateAsync(creative, ct);
        return CreativeDto.From(creative);
    }

    public async ValueTask<Result<CreativeDto>> Handle(ReviewCreativeCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 } me) return Result<CreativeDto>.Unauthorized(Campaigning.SignIn);
        if (command.Reason?.Trim().Length > Creative.ReasonMaxLength)
            return Result<CreativeDto>.Invalid(new ValidationError($"The reason is at most {Creative.ReasonMaxLength} characters."));
        var creative = await creatives.FirstOrDefaultAsync(new CreativeByIdSpec(command.Id), ct);
        if (creative is null) return Result<CreativeDto>.NotFound($"There is no creative {command.Id}.");
        if (creative.Version != command.BasedOn)
            return Result<CreativeDto>.Conflict("The creative changed since you saw it. Reload and review it again.");
        var now = clock.GetUtcNow();
        if (command.Approve) creative.Approve(me, now);
        else creative.Reject(command.Reason, me, now);
        await changes.AddAsync(Record(creative, command.Approve ? ChangeActions.Approved : ChangeActions.Rejected, me, now), ct);
        await creatives.UpdateAsync(creative, ct);
        return CreativeDto.From(creative);
    }

    private static AdChange Record(Creative c, string action, string by, DateTimeOffset at) =>
        Campaigning.Change(ChangeKinds.Creative, c.Id, action, c.Title ?? c.Alt ?? "", new
        {
            c.CampaignId, Creative = c.Data(), c.Status, c.RejectReason
        }, by, at);
}
