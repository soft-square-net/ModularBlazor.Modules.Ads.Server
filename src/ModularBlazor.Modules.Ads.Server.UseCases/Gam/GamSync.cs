using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Messaging;
using ModularBlazor.Modules.Ads.Server.Core.Gam;
using ModularBlazor.Modules.Ads.Server.Core.Settings;
using ModularBlazor.Modules.Ads.Server.UseCases.Settings;

namespace ModularBlazor.Modules.Ads.Server.UseCases.Gam;

public sealed record GamChange(string Action, string Rule, string? Detail = null);

public sealed record GamSyncResult(bool DryRun, bool Succeeded, int SettingsVersion, IReadOnlyList<GamChange> Changes, IReadOnlyList<string> Problems);

public sealed record GamSyncRunDto(DateTimeOffset RunAt, string RunBy, bool DryRun, bool Succeeded, int SettingsVersion,
    int Created, int Updated, int Unchanged, int Deactivated, string Summary)
{
    public static GamSyncRunDto From(GamSyncRun run) => new(run.RunAt, run.RunBy, run.DryRun, run.Succeeded, run.SettingsVersion,
        run.Created, run.Updated, run.Unchanged, run.Deactivated, run.Summary);
}

/// <summary>Whether the sync can run (the host has the key, the settings have a network), and its last run.</summary>
public sealed record GamStatusDto(bool KeyConfigured, string? NetworkCode, GamSyncRunDto? LastRun);

public sealed record GetGamStatusQuery : IQuery<Result<GamStatusDto>>;

/// <summary>Sync the floor table to GAM's unified pricing rules; <paramref name="DryRun"/> only reports what it would do.</summary>
public sealed record SyncGamCommand(bool DryRun) : ICommand<Result<GamSyncResult>>;

/// <summary>
/// The floor sync. Plans the rules from the current settings (<see cref="PricingPlanner"/>), resolves countries and
/// device categories to GAM names, then creates, updates, activates and deactivates only rules named
/// <c>ads-server: …</c>; every other rule in the network is never touched. Each run is recorded.
/// </summary>
public sealed class GamSyncHandlers(AdsSettingsReader reader, IGamPricingRules gam, IRepository<GamSyncRun> runs,
    IAccessScopes access, IOptions<AdsOptions> options, TimeProvider clock) :
    IQueryHandler<GetGamStatusQuery, Result<GamStatusDto>>,
    ICommandHandler<SyncGamCommand, Result<GamSyncResult>>
{
    /// <summary>GAM device category display names for the floor devices.</summary>
    public static readonly IReadOnlyDictionary<string, string> DeviceNames = new Dictionary<string, string>
    {
        [FloorDevices.Mobile] = "Smartphone",
        [FloorDevices.Desktop] = "Desktop"
    };

    public async ValueTask<Result<GamStatusDto>> Handle(GetGamStatusQuery query, CancellationToken ct)
    {
        var settings = await reader.CurrentAsync(ct);
        var last = await runs.FirstOrDefaultAsync(new LatestGamSyncRunSpec(), ct);
        return new GamStatusDto(options.Value.Gam.Configured, settings.Settings.GamNetworkCode, last is null ? null : GamSyncRunDto.From(last));
    }

    public async ValueTask<Result<GamSyncResult>> Handle(SyncGamCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 } me) return Result<GamSyncResult>.Unauthorized("Sign in first.");
        if (!options.Value.Gam.Configured)
            return Result<GamSyncResult>.Unavailable("The GAM sync is off: the host has no service account key (Modules:Settings:ads:Ads:Gam:ServiceAccountJson).");
        var current = await reader.CurrentAsync(ct);
        if (current.Settings.GamNetworkCode is not { Length: > 0 } network)
            return Result<GamSyncResult>.Invalid(new ValidationError("Set the GAM network code first."));

        var changes = new List<GamChange>();
        var problems = new List<string>();
        var succeeded = true;
        try
        {
            await RunAsync(current.Settings, network, command.DryRun, changes, problems, ct);
        }
        catch (GamException e)
        {
            succeeded = false;
            problems.Add(e.Message);
        }

        int Count(string action) => changes.Count(c => c.Action == action);
        var run = GamSyncRun.Record(me, clock.GetUtcNow(), command.DryRun, succeeded, current.Version,
            Count("create"), Count("update"), Count("unchanged"), Count("deactivate"),
            changes.Select(c => $"{c.Action}: {c.Rule}{(c.Detail is null ? "" : " — " + c.Detail)}").Concat(problems.Select(p => "problem: " + p)));
        await runs.AddAsync(run, ct);
        return new GamSyncResult(command.DryRun, succeeded, current.Version, changes, problems);
    }

    private async Task RunAsync(AdsSettings settings, string network, bool dryRun, List<GamChange> changes, List<string> problems, CancellationToken ct)
    {
        var plan = PricingPlanner.Plan(settings);
        problems.AddRange(plan.Problems);

        var isoCodes = plan.Rules.SelectMany(r => r.Countries.Concat(r.ExcludedCountries)).Distinct().ToList();
        var geos = isoCodes.Count == 0 ? new Dictionary<string, string>() : await gam.CountriesAsync(network, isoCodes, ct);
        foreach (var missing in isoCodes.Where(c => !geos.ContainsKey(c))) problems.Add($"GAM has no country '{missing}'; it is left out.");
        var devices = plan.Rules.Any(r => r.Device != FloorDevices.Any) ? await gam.DeviceCategoriesAsync(network, ct) : new Dictionary<string, string>();

        var desired = new List<GamRuleSpec>();
        foreach (var rule in plan.Rules)
        {
            string? device = null;
            if (rule.Device != FloorDevices.Any)
            {
                if (!devices.TryGetValue(DeviceNames[rule.Device], out device))
                {
                    problems.Add($"GAM has no device category '{DeviceNames[rule.Device]}'; rule {rule.DisplayName} is skipped.");
                    continue;
                }
            }
            var targeted = rule.Countries.Where(geos.ContainsKey).Select(c => geos[c]).Order().ToList();
            if (rule.Countries.Count > 0 && targeted.Count == 0)
            {
                problems.Add($"Rule {rule.DisplayName} has no country GAM knows; it is skipped.");
                continue;
            }
            var excluded = rule.ExcludedCountries.Where(geos.ContainsKey).Select(c => geos[c]).Order().ToList();
            var floors = rule.Floors.Select(f => new GamFloor(f.Format == FloorFormats.Video ? "VIDEO" : "DISPLAY", f.Size, f.CpmUsd)).ToList();
            desired.Add(new GamRuleSpec(rule.DisplayName, targeted, excluded, device, floors));
        }

        var existing = await gam.ListAsync(network, PricingPlanner.NamePrefix, ct);
        var byName = existing.Where(e => e.Status != "ARCHIVED").GroupBy(e => e.Spec.DisplayName).ToDictionary(g => g.Key, g => g.First());
        var activate = new List<string>();
        foreach (var spec in desired)
        {
            if (byName.TryGetValue(spec.DisplayName, out var stored))
            {
                if (stored.Spec.SameAs(spec)) changes.Add(new GamChange("unchanged", spec.DisplayName));
                else
                {
                    changes.Add(new GamChange("update", spec.DisplayName, Describe(spec)));
                    if (!dryRun) await gam.UpdateAsync(stored.Name, spec, ct);
                }
                if (stored.Status != "ACTIVE")
                {
                    changes.Add(new GamChange("activate", spec.DisplayName));
                    activate.Add(stored.Name);
                }
            }
            else
            {
                changes.Add(new GamChange("create", spec.DisplayName, Describe(spec)));
                if (!dryRun) activate.Add(await gam.CreateAsync(network, spec, ct));
            }
        }
        var wanted = desired.Select(d => d.DisplayName).ToHashSet(StringComparer.Ordinal);
        var stale = byName.Values.Where(e => e.Status == "ACTIVE" && !wanted.Contains(e.Spec.DisplayName)).ToList();
        foreach (var rule in stale) changes.Add(new GamChange("deactivate", rule.Spec.DisplayName, "no longer in the floor table"));

        if (dryRun) return;
        if (activate.Count > 0) await gam.ActivateAsync(network, activate, ct);
        if (stale.Count > 0) await gam.DeactivateAsync(network, [.. stale.Select(s => s.Name)], ct);
    }

    private static string Describe(GamRuleSpec spec) =>
        string.Join(", ", spec.Floors.Select(f => $"{f.Format.ToLowerInvariant()} {f.Size?.ToString() ?? "all sizes"} ≥ ${f.CpmUsd:0.00}"));
}
