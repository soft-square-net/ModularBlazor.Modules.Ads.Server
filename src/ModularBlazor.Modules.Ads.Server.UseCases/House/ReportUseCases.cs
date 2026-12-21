using ModularBlazor.Modules.Ads.Server.Core.Campaigns;
using ModularBlazor.Modules.Ads.Server.Core.House;
using ModularBlazor.Modules.Ads.Server.UseCases.Settings;

namespace ModularBlazor.Modules.Ads.Server.UseCases.House;

/// <summary>A campaign's report for the days <paramref name="From"/> to <paramref name="To"/> (<c>yyyy-MM-dd</c>, both included; the last 30 days when missing).</summary>
public sealed record GetCampaignReportQuery(int CampaignId, string? From, string? To) : IQuery<Result<CampaignReport>>;

public sealed class ReportHandlers(IReadRepository<Campaign> campaigns, IReadRepository<HouseStat> stats, AdsSettingsReader reader, TimeProvider clock) :
    IQueryHandler<GetCampaignReportQuery, Result<CampaignReport>>
{
    public async ValueTask<Result<CampaignReport>> Handle(GetCampaignReportQuery query, CancellationToken ct)
    {
        var today = HouseDecider.DayNumberOf(clock.GetUtcNow());
        if (HouseReports.Range(query.From, query.To, today, out var error) is not { } range)
            return Result<CampaignReport>.Invalid(new ValidationError(error ?? "Give the days as yyyy-MM-dd."));
        var campaign = await campaigns.FirstOrDefaultAsync(new CampaignByIdSpec(query.CampaignId), ct);
        if (campaign is null) return Result<CampaignReport>.NotFound($"There is no campaign {query.CampaignId}.");

        var settings = (await reader.CurrentAsync(ct)).Settings;
        var inRange = await stats.ListAsync(new HouseStatsOfCampaignRangeSpec(campaign.Id, range.From, range.To), ct);
        var shownTotal = (await stats.ListAsync(new HouseStatsOfCampaignsSpec([campaign.Id]), ct)).Sum(s => s.Shown);
        return HouseReports.Build(campaign, settings, inRange, shownTotal, today, range.From, range.To);
    }
}
