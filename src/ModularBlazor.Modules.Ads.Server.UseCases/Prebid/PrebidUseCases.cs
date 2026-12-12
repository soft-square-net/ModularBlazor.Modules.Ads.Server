using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using ModularBlazor.Modules.Ads.Server.Core.Prebid;
using ModularBlazor.Modules.Ads.Server.Core.Settings;
using ModularBlazor.Modules.Ads.Server.Core.Stats;
using ModularBlazor.Modules.Ads.Server.UseCases.Settings;

namespace ModularBlazor.Modules.Ads.Server.UseCases.Prebid;

/// <summary>Reads a header of the request being answered (implemented in Web); the viewer's country comes from one.</summary>
public interface IRequestHeaders
{
    string? Get(string name);
}

/// <summary>The floors for the viewer's tier, and the header the tier came from (the answer varies by it).</summary>
public sealed record FloorsAnswer(JsonObject Data, string VaryHeader);

public sealed record GetFloorsQuery : IQuery<Result<FloorsAnswer>>;

public sealed record GetCurrencyFileQuery : IQuery<Result<JsonObject>>;

/// <summary>Auction summaries from a page view (anonymous). The result is how many events were counted.</summary>
public sealed record RecordBidReportCommand(BidReport Report) : ICommand<Result<int>>;

/// <summary>What our Prebid Server asks for (<c>?request-ids=[…]&amp;imp-ids=[…]</c>), with the token it sent.</summary>
public sealed record GetPbsStoredQuery(string? Token, IReadOnlyList<string> RequestIds, IReadOnlyList<string> ImpIds) : IQuery<Result<JsonObject>>;

public sealed record GetLineItemPlanQuery : IQuery<Result<LineItemPlan>>;

public sealed record GetMeasurementQuery(int Days) : IQuery<Result<MeasurementReport>>;

public sealed class PrebidHandlers(AdsSettingsReader reader, IRequestHeaders headers, IRepository<BidStat> stats,
    IOptions<AdsOptions> options, TimeProvider clock) :
    IQueryHandler<GetFloorsQuery, Result<FloorsAnswer>>,
    IQueryHandler<GetCurrencyFileQuery, Result<JsonObject>>,
    ICommandHandler<RecordBidReportCommand, Result<int>>,
    IQueryHandler<GetPbsStoredQuery, Result<JsonObject>>,
    IQueryHandler<GetLineItemPlanQuery, Result<LineItemPlan>>,
    IQueryHandler<GetMeasurementQuery, Result<MeasurementReport>>
{
    public const string Off = "Header bidding is off for this site.";
    public const int MaxDays = 90;

    public async ValueTask<Result<FloorsAnswer>> Handle(GetFloorsQuery query, CancellationToken ct)
    {
        var current = await reader.CurrentAsync(ct);
        var settings = current.Settings;
        if (!settings.Prebid.Enabled) return Result<FloorsAnswer>.NotFound(Off);
        var tier = TierOfViewer(settings);
        return new FloorsAnswer(FloorsData.Build(settings, tier, current.Version), settings.Prebid.GeoHeader);
    }

    public async ValueTask<Result<JsonObject>> Handle(GetCurrencyFileQuery query, CancellationToken ct)
    {
        var settings = (await reader.CurrentAsync(ct)).Settings;
        return settings.Prebid.Enabled ? CurrencyFile.Build(settings.Prebid, clock.GetUtcNow()) : Result<JsonObject>.NotFound(Off);
    }

    public async ValueTask<Result<int>> Handle(RecordBidReportCommand command, CancellationToken ct)
    {
        var settings = (await reader.CurrentAsync(ct)).Settings;
        if (!settings.Prebid.Enabled) return Result<int>.NotFound(Off);
        var (counters, skipped, problem) = BidStatBuilder.Build(settings, command.Report, TierOfViewer(settings), clock.GetUtcNow());
        if (problem is not null) return Result<int>.Invalid(new ValidationError(problem));
        // A counter's first write of the day can collide with another page view's (the unique index refuses the second);
        // that request fails and its summary is lost, which sampled statistics tolerate.
        foreach (var (key, add) in counters) await AddAsync(key, add, ct);
        return command.Report.Events.Count - skipped;
    }

    public async ValueTask<Result<JsonObject>> Handle(GetPbsStoredQuery query, CancellationToken ct)
    {
        var token = options.Value.Pbs.Token;
        if (string.IsNullOrEmpty(token)) return Result<JsonObject>.NotFound("Prebid Server is not set up on this host.");
        if (!SameToken(token, query.Token)) return Result<JsonObject>.Unauthorized("The token is wrong.");
        var settings = (await reader.CurrentAsync(ct)).Settings;
        return PbsStoredRequests.Answer(settings, query.RequestIds, query.ImpIds, DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime));
    }

    public async ValueTask<Result<LineItemPlan>> Handle(GetLineItemPlanQuery query, CancellationToken ct) =>
        LineItemPlanner.Plan((await reader.CurrentAsync(ct)).Settings);

    public async ValueTask<Result<MeasurementReport>> Handle(GetMeasurementQuery query, CancellationToken ct)
    {
        var days = Math.Clamp(query.Days, 1, MaxDays);
        var now = clock.GetUtcNow();
        var from = BidStatKey.DayOf(now.AddDays(-(days - 1)));
        var rows = await stats.ListAsync(new BidStatsSinceSpec(from), ct);
        var settings = (await reader.CurrentAsync(ct)).Settings;
        return Measurement.Build(settings, rows, from, BidStatKey.DayOf(now));
    }

    private string TierOfViewer(AdsSettings settings) => settings.TierOf(headers.Get(settings.Prebid.GeoHeader)?.Trim());

    private async Task AddAsync(BidStatKey key, (long Events, decimal Estimated) add, CancellationToken ct)
    {
        if (await stats.FirstOrDefaultAsync(new BidStatByKeySpec(key), ct) is { } row)
        {
            row.Add(add.Events, add.Estimated);
            await stats.UpdateAsync(row, ct);
            return;
        }
        var created = new BidStat(key);
        created.Add(add.Events, add.Estimated);
        await stats.AddAsync(created, ct);
    }

    private static bool SameToken(string expected, string? given) =>
        given is not null && CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(expected)), SHA256.HashData(Encoding.UTF8.GetBytes(given)));
}
