using Ardalis.Result;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ModularBlazor.Modules.Ads.Server.Core.Settings;
using ModularBlazor.Modules.Ads.Server.Core.Stats;
using ModularBlazor.Modules.Ads.Server.Infrastructure.Data;
using ModularBlazor.Modules.Ads.Server.UseCases;
using ModularBlazor.Modules.Ads.Server.UseCases.Prebid;
using ModularBlazor.Modules.Ads.Server.UseCases.Settings;
using Shouldly;
using soft.square.net.WebApi.Data;
using Xunit;

namespace ModularBlazor.Modules.Ads.Server.IntegrationTests.Data;

/// <summary>The header-bidding use cases on the real data layer (SQLite): the counters, the floors per tier, the token.</summary>
public class PrebidDataTests : IDisposable
{
    private readonly AdsDatabase _db = new();
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 9, 0, 0, TimeSpan.Zero);
    private CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _db.Dispose();

    private sealed class Headers(string? country) : IRequestHeaders
    {
        public string? Get(string name) => name == "CF-IPCountry" ? country : null;
    }

    private async Task SaveAsync(AdsSettings settings)
    {
        await using var context = _db.For("acme");
        await new EfRepository<AdsPolicy>(context).AddAsync(AdsPolicy.Create(settings, "u1", Now, null), Ct);
    }

    private static AdsSettings WithPrebid() => AdsSettings.Starter() with
    {
        Floors =
        [
            new FloorRule { Tier = "sa", CpmUsd = 0.4m },
            new FloorRule { Tier = "row", CpmUsd = 0.05m }
        ],
        Prebid = new PrebidSettings
        {
            Enabled = true, PbsUrl = "https://pbs.example.com",
            Bidders = [new Bidder { Code = "rubicon", Params = new Dictionary<string, string> { ["*"] = """{"zoneId":1}""" } }]
        }
    };

    private PrebidHandlers Handlers(AdsDbContext context, string? country = null, string? token = null) =>
        new(new AdsSettingsReader(new EfRepository<AdsPolicy>(context)), new Headers(country), new EfRepository<BidStat>(context),
            Options.Create(new AdsOptions { Pbs = new PbsOptions { Token = token } }), new FixedClock(Now));

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [Fact]
    public async Task Reports_add_to_one_counter_per_key_and_stay_in_their_tenant()
    {
        await SaveAsync(WithPrebid());
        var report = new BidReport(10, [new("rubicon", "top-banner", "728x90", "bid", 0.373m), new("rubicon", "top-banner", "728x90", "timeout", null)]);

        for (var i = 0; i < 2; i++)
        {
            await using var context = _db.For("acme");
            var result = await Handlers(context, country: "SA").Handle(new RecordBidReportCommand(report), Ct);
            result.Value.ShouldBe(2);
        }

        await using var read = _db.For("acme");
        var rows = await read.BidStats.OrderBy(s => s.Outcome).ToListAsync(Ct);
        rows.Count.ShouldBe(2);
        rows[0].Outcome.ShouldBe("bid");
        (rows[0].Tier, rows[0].CpmBucket, rows[0].Events, rows[0].Estimated).ShouldBe(("sa", 0.37m, 2L, 20m));

        await using var other = _db.For("globex");
        (await other.BidStats.CountAsync(Ct)).ShouldBe(0);
    }

    [Fact]
    public async Task Reports_are_refused_while_header_bidding_is_off()
    {
        await SaveAsync(AdsSettings.Starter());
        await using var context = _db.For("acme");
        var result = await Handlers(context).Handle(new RecordBidReportCommand(new BidReport(10, [])), Ct);
        result.Status.ShouldBe(ResultStatus.NotFound);
    }

    [Theory]
    [InlineData("SA", "v1-sa", 0.4)]
    [InlineData("sa", "v1-sa", 0.4)]
    [InlineData("XX", "v1-row", 0.05)]
    [InlineData(null, "v1-row", 0.05)]
    public async Task The_floors_follow_the_viewers_country_header(string? country, string version, double floor)
    {
        await SaveAsync(WithPrebid());
        await using var context = _db.For("acme");
        var answer = (await Handlers(context, country).Handle(new GetFloorsQuery(), Ct)).Value;
        answer.VaryHeader.ShouldBe("CF-IPCountry");
        var group = answer.Data["modelGroups"]![0]!;
        group["modelVersion"]!.GetValue<string>().ShouldBe(version);
        group["default"]!.GetValue<decimal>().ShouldBe((decimal)floor);
    }

    [Fact]
    public async Task Stored_requests_need_the_hosts_token()
    {
        await SaveAsync(WithPrebid());
        await using var context = _db.For("acme");
        (await Handlers(context, token: null).Handle(new GetPbsStoredQuery("x", ["ads"], []), Ct)).Status.ShouldBe(ResultStatus.NotFound);
        (await Handlers(context, token: "s3cret").Handle(new GetPbsStoredQuery("wrong", ["ads"], []), Ct)).Status.ShouldBe(ResultStatus.Unauthorized);
        (await Handlers(context, token: "s3cret").Handle(new GetPbsStoredQuery(null, ["ads"], []), Ct)).Status.ShouldBe(ResultStatus.Unauthorized);
        var ok = await Handlers(context, token: "s3cret").Handle(new GetPbsStoredQuery("s3cret", ["ads"], ["ads-top-banner"]), Ct);
        ok.IsSuccess.ShouldBeTrue();
        ok.Value["requests"]!["ads"].ShouldNotBeNull();
        ok.Value["imps"]!["ads-top-banner"]!["ext"]!["prebid"]!["bidder"]!["rubicon"]!["zoneId"]!.GetValue<int>().ShouldBe(1);
    }

    [Fact]
    public async Task The_measurement_reads_the_stored_counters()
    {
        await SaveAsync(WithPrebid());
        await using (var write = _db.For("acme"))
        {
            var report = new BidReport(100, [.. Enumerable.Range(0, 30).Select(_ => new BidEvent("rubicon", "top-banner", "728x90", "won", 0.5m))]);
            await Handlers(write, "SA").Handle(new RecordBidReportCommand(report), Ct);
            await Handlers(write, "SA").Handle(new RecordBidReportCommand(report), Ct);
        }
        await using var context = _db.For("acme");
        var measured = (await Handlers(context).Handle(new GetMeasurementQuery(14), Ct)).Value;
        measured.Tiers.Single(t => t.Tier == "sa").Won.ShouldBe(60m);
        measured.Bidders.Single().Won.ShouldBe(60m);
    }
}
