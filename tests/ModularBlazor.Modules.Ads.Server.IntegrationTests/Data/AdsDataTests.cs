using Microsoft.EntityFrameworkCore;
using ModularBlazor.Modules.Ads.Server.Core.AdsOff;
using ModularBlazor.Modules.Ads.Server.Core.Gam;
using ModularBlazor.Modules.Ads.Server.Core.Settings;
using ModularBlazor.Modules.Ads.Server.Infrastructure.Data;
using Shouldly;
using soft.square.net.WebApi.Data;
using Xunit;

namespace ModularBlazor.Modules.Ads.Server.IntegrationTests.Data;

public class AdsDataTests : IDisposable
{
    private readonly AdsDatabase _db = new();
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 9, 0, 0, TimeSpan.Zero);
    private CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Settings_versions_are_kept_per_tenant_and_read_back()
    {
        await using (var acme = _db.For("acme"))
        {
            var policies = new EfRepository<AdsPolicy>(acme);
            await policies.AddAsync(AdsPolicy.Create(AdsSettings.Starter(), "u1", Now, "first"), Ct);
        }
        await using (var acme = _db.For("acme"))
        {
            var policies = new EfRepository<AdsPolicy>(acme);
            var policy = (await policies.FirstOrDefaultAsync(new TrackedAdsPolicySpec(), Ct))!;
            policy.Save(1, AdsSettings.Starter() with { GamNetworkCode = "1234567" }, "u2", Now.AddMinutes(5), null);
            await policies.UpdateAsync(policy, Ct);
        }
        await using (var acme = _db.For("acme"))
        {
            var history = new AdsSettingsHistory(acme);
            var page = await history.ListAsync(1, 10, Ct);
            page.Items.Select(v => (v.Version, v.SavedBy)).ShouldBe([(2, "u2"), (1, "u1")]);
            (await history.GetAsync(2, Ct))!.Settings.GamNetworkCode.ShouldBe("1234567");
            (await history.GetAsync(1, Ct))!.Settings.Labels["ar"].ShouldBe("إعلان");
        }
        await using var other = _db.For("globex");
        (await other.Policies.CountAsync(Ct)).ShouldBe(0);
        (await new AdsSettingsHistory(other).ListAsync(1, 10, Ct)).Total.ShouldBe(0);
    }

    [Fact]
    public async Task A_stale_save_loses_on_the_version_token()
    {
        await using (var setup = _db.For("acme"))
            await new EfRepository<AdsPolicy>(setup).AddAsync(AdsPolicy.Create(AdsSettings.Starter(), "u1", Now, null), Ct);

        await using var first = _db.For("acme");
        await using var second = _db.For("acme");
        var a = (await new EfRepository<AdsPolicy>(first).FirstOrDefaultAsync(new TrackedAdsPolicySpec(), Ct))!;
        var b = (await new EfRepository<AdsPolicy>(second).FirstOrDefaultAsync(new TrackedAdsPolicySpec(), Ct))!;
        a.Save(1, AdsSettings.Starter(), "u1", Now, null);
        b.Save(1, AdsSettings.Starter(), "u2", Now, null);
        await new EfRepository<AdsPolicy>(first).UpdateAsync(a, Ct);
        await Should.ThrowAsync<DbUpdateException>(() => new EfRepository<AdsPolicy>(second).UpdateAsync(b, Ct));
    }

    [Fact]
    public async Task Ads_off_posts_are_unique_per_tenant_and_searchable()
    {
        await using (var acme = _db.For("acme"))
        {
            var posts = new EfRepository<AdsOffPost>(acme);
            await posts.AddAsync(AdsOffPost.Create("abc123", "obituary", "u1", Now), Ct);
            await posts.AddAsync(AdsOffPost.Create("xyz789", null, "u1", Now.AddMinutes(1)), Ct);
        }
        await using (var globex = _db.For("globex"))
            await new EfRepository<AdsOffPost>(globex).AddAsync(AdsOffPost.Create("abc123", null, "u9", Now), Ct);

        await using (var acme = _db.For("acme"))
        {
            var posts = new EfRepository<AdsOffPost>(acme);
            (await posts.ListAsync(new AdsOffSearchSpec(null, 0, 10), Ct)).Select(p => p.PublicId).ShouldBe(["xyz789", "abc123"]);
            (await posts.ListAsync(new AdsOffSearchSpec("obit", 0, 10), Ct)).ShouldHaveSingleItem().PublicId.ShouldBe("abc123");
            (await posts.AnyAsync(new AdsOffByPublicIdSpec("abc123"), Ct)).ShouldBeTrue();
            await Should.ThrowAsync<DbUpdateException>(() => posts.AddAsync(AdsOffPost.Create("abc123", null, "u1", Now), Ct));
        }
    }

    [Fact]
    public async Task The_latest_gam_run_is_found()
    {
        await using (var acme = _db.For("acme"))
        {
            var runs = new EfRepository<GamSyncRun>(acme);
            await runs.AddAsync(GamSyncRun.Record("u1", Now, true, true, 1, 2, 0, 0, 0, ["create: a"]), Ct);
            await runs.AddAsync(GamSyncRun.Record("u1", Now.AddHours(1), false, false, 1, 0, 0, 0, 0, ["problem: x"]), Ct);
        }
        await using var read = _db.For("acme");
        var latest = await new EfRepository<GamSyncRun>(read).FirstOrDefaultAsync(new LatestGamSyncRunSpec(), Ct);
        latest!.Succeeded.ShouldBeFalse();
        latest.Summary.ShouldBe("problem: x");
    }
}
