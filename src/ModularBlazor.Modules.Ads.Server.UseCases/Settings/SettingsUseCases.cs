using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Messaging;
using ModularBlazor.Modules.Ads.Server.Core.Settings;

namespace ModularBlazor.Modules.Ads.Server.UseCases.Settings;

public sealed record GetAdsSettingsQuery : IQuery<Result<AdsSettingsDto>>;

public sealed record GetAdsStarterQuery : IQuery<Result<AdsSettings>>;

public sealed record ListAdsVersionsQuery(int Page, int PageSize) : IQuery<Result<AdsVersionPage>>;

public sealed record GetAdsVersionQuery(int Version) : IQuery<Result<AdsSettingsDto>>;

/// <summary>
/// Save the settings as their next version. <paramref name="BasedOn"/> is the version the editor opened (0 for the
/// starter); when someone saved since, it is refused (409) so it cannot undo their change.
/// </summary>
public sealed record SaveAdsSettingsCommand(int BasedOn, AdsSettings Settings, string? Comment) : ICommand<Result<AdsSettingsDto>>;

public sealed class SettingsQueryHandlers(AdsSettingsReader reader, IAdsSettingsHistory history, IOptions<AdsOptions> options) :
    IQueryHandler<GetAdsSettingsQuery, Result<AdsSettingsDto>>,
    IQueryHandler<GetAdsStarterQuery, Result<AdsSettings>>,
    IQueryHandler<ListAdsVersionsQuery, Result<AdsVersionPage>>,
    IQueryHandler<GetAdsVersionQuery, Result<AdsSettingsDto>>
{
    public async ValueTask<Result<AdsSettingsDto>> Handle(GetAdsSettingsQuery query, CancellationToken ct) =>
        await reader.CurrentAsync(ct);

    public ValueTask<Result<AdsSettings>> Handle(GetAdsStarterQuery query, CancellationToken ct) =>
        ValueTask.FromResult(Result<AdsSettings>.Success(AdsSettings.Starter()));

    public async ValueTask<Result<AdsVersionPage>> Handle(ListAdsVersionsQuery query, CancellationToken ct)
    {
        var size = Math.Clamp(query.PageSize, 1, options.Value.MaxPageSize);
        return await history.ListAsync(Math.Max(1, query.Page), size, ct);
    }

    public async ValueTask<Result<AdsSettingsDto>> Handle(GetAdsVersionQuery query, CancellationToken ct) =>
        await history.GetAsync(query.Version, ct) is { } found
            ? found
            : Result<AdsSettingsDto>.NotFound($"There is no ads settings version {query.Version}.");
}

public sealed class SaveAdsSettingsHandler(IRepository<AdsPolicy> policies, IAccessScopes access, TimeProvider clock) :
    ICommandHandler<SaveAdsSettingsCommand, Result<AdsSettingsDto>>
{
    public async ValueTask<Result<AdsSettingsDto>> Handle(SaveAdsSettingsCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 } me) return Result<AdsSettingsDto>.Unauthorized("Sign in first.");
        if (command.Settings is null) return Result<AdsSettingsDto>.Invalid(new ValidationError("Send the settings."));
        var problems = command.Settings.Validate();
        if (problems.Count > 0) return Result<AdsSettingsDto>.Invalid([.. problems.Select(p => new ValidationError(p))]);
        if (command.Comment is { Length: > AdsPolicy.CommentMaxLength })
            return Result<AdsSettingsDto>.Invalid(new ValidationError($"The comment is at most {AdsPolicy.CommentMaxLength} characters."));

        var now = clock.GetUtcNow();
        var policy = await policies.FirstOrDefaultAsync(new TrackedAdsPolicySpec(), ct);
        var current = policy?.Version ?? 0;
        if (command.BasedOn != current)
            return Result<AdsSettingsDto>.Conflict(
                $"The ads settings changed since you opened them (you had version {command.BasedOn}, they are now {current}). Reload and make your change again.");

        AdsPolicyVersion saved;
        if (policy is null)
        {
            policy = AdsPolicy.Create(command.Settings, me, now, command.Comment);
            saved = policy.Versions.Single();
            await policies.AddAsync(policy, ct);
        }
        else
        {
            saved = policy.Save(command.BasedOn, command.Settings, me, now, command.Comment);
            await policies.UpdateAsync(policy, ct);
        }
        return new AdsSettingsDto(saved.Number, false, saved.SavedBy, saved.SavedAt, saved.Comment, saved.Read());
    }
}
