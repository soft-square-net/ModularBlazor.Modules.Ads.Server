using Microsoft.Extensions.Options;
using ModularBlazor.Modules.Ads.Server.Core.Campaigns;
using ModularBlazor.Modules.Ads.Server.UseCases.Settings;

namespace ModularBlazor.Modules.Ads.Server.UseCases.Campaigns;

/// <summary>A campaign, with how many creatives it has and how many of them are approved (only those are shown).</summary>
public sealed record CampaignDto(int Id, int Version, CampaignData Campaign, string AdvertiserName, int Creatives, int Approved,
    string UpdatedBy, DateTimeOffset UpdatedAt);

public sealed record CampaignPage(IReadOnlyList<CampaignDto> Items, int Page, int PageSize, int Total);

public sealed record CampaignDetail(CampaignDto Campaign, IReadOnlyList<CreativeDto> Creatives);

/// <summary>A slot type a campaign can target, with its sizes as <c>300x250</c>.</summary>
public sealed record CampaignSlotOption(string Code, string Kind, IReadOnlyList<string> Sizes);

/// <summary>A country tier and its pricing currency; <see cref="PerUsd"/> is null when there is no exchange rate for it.</summary>
public sealed record CampaignTierOption(string Code, string Name, string Currency, decimal? PerUsd);

/// <summary>What the campaign form needs from the settings, for someone who may not read the settings themselves.</summary>
public sealed record CampaignOptions(IReadOnlyList<CampaignSlotOption> SlotTypes, IReadOnlyList<CampaignTierOption> Tiers, IReadOnlyList<string> Currencies);

public sealed record ListCampaignsQuery(int? AdvertiserId, string? Search, int Page, int PageSize) : IQuery<Result<CampaignPage>>;

public sealed record GetCampaignQuery(int Id) : IQuery<Result<CampaignDetail>>;

public sealed record GetCampaignOptionsQuery : IQuery<Result<CampaignOptions>>;

public sealed record CreateCampaignCommand(CampaignData Campaign) : ICommand<Result<CampaignDto>>;

/// <summary><paramref name="BasedOn"/> is the version the editor opened; when someone saved since, it is refused (409).</summary>
public sealed record UpdateCampaignCommand(int Id, int BasedOn, CampaignData Campaign) : ICommand<Result<CampaignDto>>;

public sealed class CampaignHandlers(IRepository<Campaign> campaigns, IRepository<Advertiser> advertisers, IRepository<Creative> creatives,
    IRepository<BookingLedger> ledgers, IRepository<AdChange> changes, AdsSettingsReader reader, IAccessScopes access,
    IOptions<AdsOptions> options, TimeProvider clock) :
    IQueryHandler<ListCampaignsQuery, Result<CampaignPage>>,
    IQueryHandler<GetCampaignQuery, Result<CampaignDetail>>,
    IQueryHandler<GetCampaignOptionsQuery, Result<CampaignOptions>>,
    ICommandHandler<CreateCampaignCommand, Result<CampaignDto>>,
    ICommandHandler<UpdateCampaignCommand, Result<CampaignDto>>
{
    public async ValueTask<Result<CampaignPage>> Handle(ListCampaignsQuery query, CancellationToken ct)
    {
        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.PageSize, 1, options.Value.MaxPageSize);
        var total = await campaigns.CountAsync(new CampaignSearchSpec(query.AdvertiserId, query.Search, 0, 0, count: true), ct);
        var items = await campaigns.ListAsync(new CampaignSearchSpec(query.AdvertiserId, query.Search, (page - 1) * size, size), ct);
        var ids = items.Select(c => c.Id).ToList();
        var owners = items.Select(c => c.AdvertiserId).Distinct().ToList();
        var names = (await advertisers.ListAsync(new AdvertisersByIdsSpec(owners), ct)).ToDictionary(a => a.Id, a => a.Name);
        var ads = (await creatives.ListAsync(new CreativesOfCampaignsSpec(ids), ct)).ToLookup(c => c.CampaignId);
        return new CampaignPage([.. items.Select(c => Dto(c, names.GetValueOrDefault(c.AdvertiserId, ""), [.. ads[c.Id]]))], page, size, total);
    }

    public async ValueTask<Result<CampaignDetail>> Handle(GetCampaignQuery query, CancellationToken ct)
    {
        var campaign = await campaigns.FirstOrDefaultAsync(new CampaignByIdSpec(query.Id), ct);
        if (campaign is null) return Result<CampaignDetail>.NotFound($"There is no campaign {query.Id}.");
        var advertiser = await advertisers.FirstOrDefaultAsync(new AdvertiserByIdSpec(campaign.AdvertiserId), ct);
        var ads = await creatives.ListAsync(new CreativesOfCampaignsSpec([campaign.Id]), ct);
        return new CampaignDetail(Dto(campaign, advertiser?.Name ?? "", ads), [.. ads.Select(CreativeDto.From)]);
    }

    public async ValueTask<Result<CampaignOptions>> Handle(GetCampaignOptionsQuery query, CancellationToken ct)
    {
        var settings = (await reader.CurrentAsync(ct)).Settings;
        var rates = settings.Prebid.Rates.ToDictionary(r => r.Currency, r => r.PerUsd, StringComparer.Ordinal);
        return new CampaignOptions(
            [.. settings.Slots.Select(s => new CampaignSlotOption(s.Code, s.Kind, [.. s.Sizes.SelectMany(x => x.Sizes).Select(x => x.ToString()).Distinct()]))],
            [.. settings.Tiers.Select(t => new CampaignTierOption(t.Code, t.Name, t.Currency,
                t.Currency == CampaignData.Usd ? 1m : rates.TryGetValue(t.Currency, out var rate) ? rate : null))],
            [.. new[] { CampaignData.Usd }.Concat(settings.Tiers.Select(t => t.Currency)).Concat(rates.Keys).Distinct()]);
    }

    public ValueTask<Result<CampaignDto>> Handle(CreateCampaignCommand command, CancellationToken ct) => SaveAsync(null, 0, command.Campaign, ct);

    public ValueTask<Result<CampaignDto>> Handle(UpdateCampaignCommand command, CancellationToken ct) =>
        SaveAsync(command.Id, command.BasedOn, command.Campaign, ct);

    private async ValueTask<Result<CampaignDto>> SaveAsync(int? id, int basedOn, CampaignData? input, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 } me) return Result<CampaignDto>.Unauthorized(Campaigning.SignIn);
        if (input is null) return Result<CampaignDto>.Invalid(new ValidationError("Send the campaign."));
        var settings = (await reader.CurrentAsync(ct)).Settings;
        var data = input.Normalized();
        var problems = data.Validate(settings);
        if (problems.Count > 0) return Campaigning.Invalid<CampaignDto>(problems);
        var advertiser = await advertisers.FirstOrDefaultAsync(new AdvertiserByIdSpec(data.AdvertiserId), ct);
        if (advertiser is null) return Result<CampaignDto>.Invalid(new ValidationError("Choose an advertiser."));

        Campaign? campaign = null;
        if (id is { } existing)
        {
            campaign = await campaigns.FirstOrDefaultAsync(new CampaignByIdSpec(existing), ct);
            if (campaign is null) return Result<CampaignDto>.NotFound($"There is no campaign {existing}.");
            if (campaign.Version != basedOn) return Result<CampaignDto>.Conflict(Campaigning.Stale("campaign"));
        }

        if (data.Pricing == PricingModels.Sponsorship && data.Status != CampaignStatuses.Cancelled)
        {
            // The ledger is read before the bookings and saved with the campaign: a sponsorship saved meanwhile changed
            // it, so this save then fails (409) instead of booking the same days twice.
            var ledger = await ledgers.FirstOrDefaultAsync(new BookingLedgerSpec(), ct);
            if (ledger is null)
            {
                ledger = new BookingLedger();
                await ledgers.AddAsync(ledger, ct);
            }
            var wanted = Booking.Of(data);
            var booked = await campaigns.ListAsync(new BookedSponsorshipsSpec(wanted.FromDay, wanted.ToDay, id ?? 0), ct);
            var clashes = booked.Where(c => Booking.Of(c.Data()).Clashes(wanted)).ToList();
            if (clashes.Count > 0)
                return Result<CampaignDto>.Conflict("Already booked for these days, slot types and sections by: "
                    + string.Join(", ", clashes.Select(c => $"{c.Name} ({Days.Write(c.FromDay)} – {Days.Write(c.ToDay)})")) + ".");
            ledger.Touch();
        }

        var now = clock.GetUtcNow();
        if (campaign is null)
        {
            campaign = Campaign.Create(data, settings, me, now);
            await campaigns.AddAsync(campaign, ct);
            await changes.AddAsync(Campaigning.Change(ChangeKinds.Campaign, campaign.Id, ChangeActions.Created, data.Name, data, me, now), ct);
        }
        else
        {
            campaign.Change(data, settings, me, now);
            // Adding the history row saves it together with the campaign and the ledger (one context, one transaction).
            await changes.AddAsync(Campaigning.Change(ChangeKinds.Campaign, campaign.Id, ChangeActions.Changed, data.Name, data, me, now), ct);
            await campaigns.UpdateAsync(campaign, ct);
        }
        var ads = await creatives.ListAsync(new CreativesOfCampaignsSpec([campaign.Id]), ct);
        return Dto(campaign, advertiser.Name, ads);
    }

    private static CampaignDto Dto(Campaign c, string advertiser, IReadOnlyCollection<Creative> ads) =>
        new(c.Id, c.Version, c.Data(), advertiser, ads.Count, ads.Count(a => a.Status == CreativeStatuses.Approved), c.UpdatedBy, c.UpdatedAt);
}
