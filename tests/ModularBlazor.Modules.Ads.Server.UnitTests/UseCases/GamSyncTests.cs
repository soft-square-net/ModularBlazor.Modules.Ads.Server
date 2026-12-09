using Microsoft.Extensions.Options;
using ModularBlazor.Modules.Ads.Server.Core.Gam;
using ModularBlazor.Modules.Ads.Server.Core.Settings;
using ModularBlazor.Modules.Ads.Server.UseCases;
using ModularBlazor.Modules.Ads.Server.UseCases.Gam;
using ModularBlazor.Modules.Ads.Server.UseCases.Settings;
using NSubstitute;
using Shouldly;
using Xunit;

namespace ModularBlazor.Modules.Ads.Server.UnitTests.UseCases;

public class GamSyncTests
{
    private readonly FakeGam _gam = new();
    private readonly IRepository<GamSyncRun> _runs = Substitute.For<IRepository<GamSyncRun>>();
    private readonly IAccessScopes _access = Substitute.For<IAccessScopes>();
    private AdsSettings _settings = AdsSettings.Starter() with
    {
        GamNetworkCode = "42",
        Floors = [new FloorRule { Tier = "eg", CpmUsd = 0.10m }, new FloorRule { Tier = "row", CpmUsd = 0.05m }]
    };

    public GamSyncTests() => _access.UserId.Returns("u1");

    private GamSyncHandlers Handlers(bool key = true)
    {
        var policies = Substitute.For<IReadRepository<AdsPolicy>>();
        policies.FirstOrDefaultAsync(Arg.Any<CurrentAdsPolicySpec>(), Arg.Any<CancellationToken>())
            .Returns(AdsPolicy.Create(_settings, "u1", TestClock.Start, null));
        var options = Options.Create(new AdsOptions { Gam = new GamOptions { ServiceAccountJson = key ? "{}" : null } });
        return new GamSyncHandlers(new AdsSettingsReader(policies), _gam, _runs, _access, options, new TestClock());
    }

    [Fact]
    public async Task Without_the_hosts_key_the_sync_is_unavailable()
    {
        var result = await Handlers(key: false).Handle(new SyncGamCommand(false), TestContext.Current.CancellationToken);
        result.Status.ShouldBe(ResultStatus.Unavailable);
        _gam.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_dry_run_reports_without_writing_and_is_recorded()
    {
        var result = await Handlers().Handle(new SyncGamCommand(true), TestContext.Current.CancellationToken);
        result.Value.Changes.Select(c => (c.Action, c.Rule)).ShouldBe([("create", "ads-server: eg any"), ("create", "ads-server: row any")]);
        _gam.Calls.ShouldNotContain(c => c.StartsWith("create") || c.StartsWith("activate"));
        await _runs.Received(1).AddAsync(Arg.Is<GamSyncRun>(r => r.DryRun && r.Created == 2), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_sync_creates_and_activates_then_a_second_one_changes_nothing()
    {
        (await Handlers().Handle(new SyncGamCommand(false), TestContext.Current.CancellationToken)).Value.Succeeded.ShouldBeTrue();
        _gam.Rules.Count.ShouldBe(2);
        _gam.Rules.ShouldAllBe(r => r.Status == "ACTIVE");
        var egypt = _gam.Rules.Single(r => r.Spec.DisplayName == "ads-server: eg any").Spec;
        egypt.TargetedGeos.ShouldBe(["networks/42/geoTargets/EG"]);
        egypt.Floors.ShouldBe([new GamFloor("DISPLAY", null, 0.10m)]);
        _gam.Rules.Single(r => r.Spec.DisplayName == "ads-server: row any").Spec.ExcludedGeos.ShouldContain("networks/42/geoTargets/EG");

        var again = await Handlers().Handle(new SyncGamCommand(false), TestContext.Current.CancellationToken);
        again.Value.Changes.ShouldAllBe(c => c.Action == "unchanged");
    }

    [Fact]
    public async Task A_changed_floor_updates_and_a_removed_tier_is_deactivated()
    {
        await Handlers().Handle(new SyncGamCommand(false), TestContext.Current.CancellationToken);
        _settings = _settings with { Floors = [new FloorRule { Tier = "eg", CpmUsd = 0.20m }] };
        var result = await Handlers().Handle(new SyncGamCommand(false), TestContext.Current.CancellationToken);
        result.Value.Changes.Select(c => (c.Action, c.Rule)).ShouldBe([("update", "ads-server: eg any"), ("deactivate", "ads-server: row any")]);
        _gam.Rules.Single(r => r.Spec.DisplayName == "ads-server: row any").Status.ShouldBe("INACTIVE");
        _gam.Rules.Single(r => r.Spec.DisplayName == "ads-server: eg any").Spec.Floors[0].CpmUsd.ShouldBe(0.20m);
    }

    [Fact]
    public async Task A_gam_error_fails_the_run_with_its_message()
    {
        _gam.FailWith = "GAM answered 403";
        var result = await Handlers().Handle(new SyncGamCommand(false), TestContext.Current.CancellationToken);
        result.Value.Succeeded.ShouldBeFalse();
        result.Value.Problems.ShouldContain("GAM answered 403");
        await _runs.Received(1).AddAsync(Arg.Is<GamSyncRun>(r => !r.Succeeded), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Rules_of_other_owners_are_never_touched()
    {
        _gam.Rules.Add(new GamRule("networks/42/pricingRules/9", "ACTIVE", new GamRuleSpec("Sales team rule", [], [], null, [])));
        await Handlers().Handle(new SyncGamCommand(false), TestContext.Current.CancellationToken);
        _gam.Rules.Single(r => r.Name.EndsWith("/9")).Status.ShouldBe("ACTIVE");
    }

    private sealed class FakeGam : IGamPricingRules
    {
        public List<GamRule> Rules { get; } = [];
        public List<string> Calls { get; } = [];
        public string? FailWith { get; set; }

        private void Fail() { if (FailWith is not null) throw new GamException(FailWith); }

        public Task<IReadOnlyList<GamRule>> ListAsync(string network, string prefix, CancellationToken ct)
        {
            Calls.Add("list"); Fail();
            return Task.FromResult<IReadOnlyList<GamRule>>([.. Rules.Where(r => r.Spec.DisplayName.StartsWith(prefix))]);
        }

        public Task<IReadOnlyDictionary<string, string>> CountriesAsync(string network, IReadOnlyCollection<string> isoCodes, CancellationToken ct)
        {
            Calls.Add("countries");
            return Task.FromResult<IReadOnlyDictionary<string, string>>(isoCodes.ToDictionary(c => c, c => $"networks/{network}/geoTargets/{c}"));
        }

        public Task<IReadOnlyDictionary<string, string>> DeviceCategoriesAsync(string network, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string> { ["Desktop"] = "d/1", ["Smartphone"] = "d/2" });

        public Task<string> CreateAsync(string network, GamRuleSpec spec, CancellationToken ct)
        {
            Calls.Add("create " + spec.DisplayName);
            var name = $"networks/{network}/pricingRules/{Rules.Count + 1}";
            Rules.Add(new GamRule(name, "INACTIVE", spec));
            return Task.FromResult(name);
        }

        public Task UpdateAsync(string name, GamRuleSpec spec, CancellationToken ct)
        {
            Calls.Add("update " + spec.DisplayName);
            var i = Rules.FindIndex(r => r.Name == name);
            Rules[i] = Rules[i] with { Spec = spec };
            return Task.CompletedTask;
        }

        public Task ActivateAsync(string network, IReadOnlyList<string> names, CancellationToken ct) => SetStatus(names, "ACTIVE");

        public Task DeactivateAsync(string network, IReadOnlyList<string> names, CancellationToken ct) => SetStatus(names, "INACTIVE");

        private Task SetStatus(IReadOnlyList<string> names, string status)
        {
            Calls.Add((status == "ACTIVE" ? "activate " : "deactivate ") + string.Join(",", names));
            for (var i = 0; i < Rules.Count; i++) if (names.Contains(Rules[i].Name)) Rules[i] = Rules[i] with { Status = status };
            return Task.CompletedTask;
        }
    }
}
