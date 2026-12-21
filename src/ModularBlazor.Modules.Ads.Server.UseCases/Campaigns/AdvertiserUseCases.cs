using System.Text.Json;
using Microsoft.Extensions.Options;
using ModularBlazor.Modules.Ads.Server.Core.Campaigns;
using ModularBlazor.Modules.Ads.Server.Core.Settings;

namespace ModularBlazor.Modules.Ads.Server.UseCases.Campaigns;

public sealed record AdvertiserDto(int Id, int Version, AdvertiserData Advertiser, string UpdatedBy, DateTimeOffset UpdatedAt)
{
    public static AdvertiserDto From(Advertiser a) => new(a.Id, a.Version, a.Data(), a.UpdatedBy, a.UpdatedAt);
}

public sealed record AdvertiserPage(IReadOnlyList<AdvertiserDto> Items, int Page, int PageSize, int Total);

public sealed record AdChangeDto(int Id, string Kind, int EntityId, string Action, string Name, string Document, string By, DateTimeOffset At);

public sealed record AdChangePage(IReadOnlyList<AdChangeDto> Items, int Page, int PageSize, int Total);

public sealed record ListAdvertisersQuery(string? Search, int Page, int PageSize) : IQuery<Result<AdvertiserPage>>;

/// <summary>Who changed advertisers, campaigns and creatives, newest first.</summary>
public sealed record ListAdChangesQuery(string? Kind, int? EntityId, int Page, int PageSize) : IQuery<Result<AdChangePage>>;

public sealed record CreateAdvertiserCommand(AdvertiserData Advertiser) : ICommand<Result<AdvertiserDto>>;

/// <summary><paramref name="BasedOn"/> is the version the editor opened; when someone saved since, it is refused (409).</summary>
public sealed record UpdateAdvertiserCommand(int Id, int BasedOn, AdvertiserData Advertiser) : ICommand<Result<AdvertiserDto>>;

internal static class Campaigning
{
    public const string SignIn = "Sign in first.";

    public static string Stale(string what) => $"The {what} changed since you opened it. Reload and make your change again.";

    public static AdChange Change<T>(string kind, int id, string action, string name, T data, string by, DateTimeOffset at) =>
        new(kind, id, action, name, JsonSerializer.Serialize(data, AdsSettingsJson.Options), by, at);

    public static Result<T> Invalid<T>(IEnumerable<string> problems) =>
        Result<T>.Invalid([.. problems.Select(p => new ValidationError(p))]);
}

public sealed class AdvertiserHandlers(IRepository<Advertiser> advertisers, IRepository<AdChange> changes, IAccessScopes access,
    IOptions<AdsOptions> options, TimeProvider clock) :
    IQueryHandler<ListAdvertisersQuery, Result<AdvertiserPage>>,
    IQueryHandler<ListAdChangesQuery, Result<AdChangePage>>,
    ICommandHandler<CreateAdvertiserCommand, Result<AdvertiserDto>>,
    ICommandHandler<UpdateAdvertiserCommand, Result<AdvertiserDto>>
{
    public async ValueTask<Result<AdvertiserPage>> Handle(ListAdvertisersQuery query, CancellationToken ct)
    {
        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.PageSize, 1, options.Value.MaxPageSize);
        var total = await advertisers.CountAsync(new AdvertiserSearchSpec(query.Search, 0, 0, count: true), ct);
        var items = await advertisers.ListAsync(new AdvertiserSearchSpec(query.Search, (page - 1) * size, size), ct);
        return new AdvertiserPage([.. items.Select(AdvertiserDto.From)], page, size, total);
    }

    public async ValueTask<Result<AdChangePage>> Handle(ListAdChangesQuery query, CancellationToken ct)
    {
        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.PageSize, 1, options.Value.MaxPageSize);
        var total = await changes.CountAsync(new AdChangesSpec(query.Kind, query.EntityId, 0, 0, count: true), ct);
        var items = await changes.ListAsync(new AdChangesSpec(query.Kind, query.EntityId, (page - 1) * size, size), ct);
        return new AdChangePage([.. items.Select(c => new AdChangeDto(c.Id, c.Kind, c.EntityId, c.Action, c.Name, c.Document, c.By, c.At))], page, size, total);
    }

    public async ValueTask<Result<AdvertiserDto>> Handle(CreateAdvertiserCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 } me) return Result<AdvertiserDto>.Unauthorized(Campaigning.SignIn);
        if (command.Advertiser is null) return Result<AdvertiserDto>.Invalid(new ValidationError("Send the advertiser."));
        var data = command.Advertiser.Normalized();
        var problems = data.Validate();
        if (problems.Count > 0) return Campaigning.Invalid<AdvertiserDto>(problems);
        var now = clock.GetUtcNow();
        var advertiser = Advertiser.Create(data, me, now);
        await advertisers.AddAsync(advertiser, ct);
        await changes.AddAsync(Campaigning.Change(ChangeKinds.Advertiser, advertiser.Id, ChangeActions.Created, data.Name, data, me, now), ct);
        return AdvertiserDto.From(advertiser);
    }

    public async ValueTask<Result<AdvertiserDto>> Handle(UpdateAdvertiserCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 } me) return Result<AdvertiserDto>.Unauthorized(Campaigning.SignIn);
        if (command.Advertiser is null) return Result<AdvertiserDto>.Invalid(new ValidationError("Send the advertiser."));
        var data = command.Advertiser.Normalized();
        var problems = data.Validate();
        if (problems.Count > 0) return Campaigning.Invalid<AdvertiserDto>(problems);
        var advertiser = await advertisers.FirstOrDefaultAsync(new AdvertiserByIdSpec(command.Id), ct);
        if (advertiser is null) return Result<AdvertiserDto>.NotFound($"There is no advertiser {command.Id}.");
        if (advertiser.Version != command.BasedOn) return Result<AdvertiserDto>.Conflict(Campaigning.Stale("advertiser"));
        var now = clock.GetUtcNow();
        advertiser.Change(data, me, now);
        // Adding the history row saves it together with the change above (one context, one transaction).
        await changes.AddAsync(Campaigning.Change(ChangeKinds.Advertiser, advertiser.Id, ChangeActions.Changed, data.Name, data, me, now), ct);
        await advertisers.UpdateAsync(advertiser, ct);
        return AdvertiserDto.From(advertiser);
    }
}
