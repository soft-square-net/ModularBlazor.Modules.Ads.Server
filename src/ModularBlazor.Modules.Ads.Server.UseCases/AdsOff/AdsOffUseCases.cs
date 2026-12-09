using Microsoft.Extensions.Options;
using ModularBlazor.Modules.Ads.Server.Core.AdsOff;

namespace ModularBlazor.Modules.Ads.Server.UseCases.AdsOff;

public sealed record AdsOffPostDto(string PublicId, string? Reason, string SetBy, DateTimeOffset SetAt)
{
    public static AdsOffPostDto From(AdsOffPost post) => new(post.PublicId, post.Reason, post.SetBy, post.SetAt);
}

public sealed record AdsOffPage(IReadOnlyList<AdsOffPostDto> Items, int Page, int PageSize, int Total);

public sealed record ListAdsOffQuery(string? Search, int Page, int PageSize) : IQuery<Result<AdsOffPage>>;

/// <summary>Turn ads off for a post; already off: the reason is not changed (idempotent, 200 with the stored row).</summary>
public sealed record TurnAdsOffCommand(string PublicId, string? Reason) : ICommand<Result<AdsOffPostDto>>;

/// <summary>Show ads again on a post; 404 when it was not off.</summary>
public sealed record TurnAdsOnCommand(string PublicId) : ICommand<Result>;

public sealed class AdsOffHandlers(IRepository<AdsOffPost> posts, IAccessScopes access, IOptions<AdsOptions> options, TimeProvider clock) :
    IQueryHandler<ListAdsOffQuery, Result<AdsOffPage>>,
    ICommandHandler<TurnAdsOffCommand, Result<AdsOffPostDto>>,
    ICommandHandler<TurnAdsOnCommand, Result>
{
    public async ValueTask<Result<AdsOffPage>> Handle(ListAdsOffQuery query, CancellationToken ct)
    {
        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.PageSize, 1, options.Value.MaxPageSize);
        var total = await posts.CountAsync(new AdsOffSearchSpec(query.Search, 0, 0, count: true), ct);
        var items = await posts.ListAsync(new AdsOffSearchSpec(query.Search, (page - 1) * size, size), ct);
        return new AdsOffPage([.. items.Select(AdsOffPostDto.From)], page, size, total);
    }

    public async ValueTask<Result<AdsOffPostDto>> Handle(TurnAdsOffCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 } me) return Result<AdsOffPostDto>.Unauthorized("Sign in first.");
        var id = command.PublicId?.Trim() ?? "";
        if (await posts.FirstOrDefaultAsync(new AdsOffByPublicIdSpec(id), ct) is { } existing) return AdsOffPostDto.From(existing);
        var post = AdsOffPost.Create(id, command.Reason, me, clock.GetUtcNow());
        await posts.AddAsync(post, ct);
        return AdsOffPostDto.From(post);
    }

    public async ValueTask<Result> Handle(TurnAdsOnCommand command, CancellationToken ct)
    {
        var post = await posts.FirstOrDefaultAsync(new AdsOffByPublicIdSpec(command.PublicId?.Trim() ?? ""), ct);
        if (post is null) return Result.NotFound($"Ads are not off for post '{command.PublicId}'.");
        await posts.DeleteAsync(post, ct);
        return Result.Success();
    }
}
