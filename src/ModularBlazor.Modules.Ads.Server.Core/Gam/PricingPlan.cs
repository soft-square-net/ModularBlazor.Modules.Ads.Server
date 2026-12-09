using ModularBlazor.Modules.Ads.Server.Core.Settings;

namespace ModularBlazor.Modules.Ads.Server.Core.Gam;

/// <summary>
/// The unified pricing rules the floor table needs in GAM: one rule per tier and device, each with up to
/// <see cref="MaxSubrules"/> floors (GAM's limit), all named <c>ads-server: …</c> so a sync only touches its own rules.
/// The default tier's rule targets every country the other tiers do not (it excludes them), so tiers never overlap.
/// </summary>
public sealed record PricingPlan(IReadOnlyList<PlannedRule> Rules, IReadOnlyList<string> Problems);

public sealed record PlannedRule(string DisplayName, string Tier, string Device, IReadOnlyList<string> Countries,
    IReadOnlyList<string> ExcludedCountries, IReadOnlyList<PlannedFloor> Floors);

/// <summary>A floor: format (display or video), size (<c>null</c> = every size), and the CPM in USD.</summary>
public sealed record PlannedFloor(string Format, AdSize? Size, decimal CpmUsd);

public static class PricingPlanner
{
    public const string NamePrefix = "ads-server: ";
    public const int MaxSubrules = 5;
    public const int MaxRules = 200;

    public static PricingPlan Plan(AdsSettings settings)
    {
        var problems = new List<string>();
        var rules = new List<PlannedRule>();
        var listed = settings.Tiers.Where(t => t.Code != settings.DefaultTier).SelectMany(t => t.Countries).Distinct().Order().ToList();
        foreach (var group in settings.Floors.GroupBy(f => (f.Tier, f.Device)).OrderBy(g => g.Key.Tier).ThenBy(g => g.Key.Device))
        {
            var (tierCode, device) = group.Key;
            var tier = settings.Tiers.FirstOrDefault(t => t.Code == tierCode);
            if (tier is null) continue;
            var isDefault = tierCode == settings.DefaultTier;
            if (!isDefault && tier.Countries.Count == 0)
            {
                problems.Add($"Tier '{tierCode}' has floors but no countries; it is skipped.");
                continue;
            }
            var floors = group.OrderBy(f => f.Format).ThenBy(f => f.Size)
                .Select(f => new PlannedFloor(f.Format, ParseSize(f.Size), f.CpmUsd)).ToList();
            if (floors.Count > MaxSubrules)
            {
                problems.Add($"Tier '{tierCode}' ({device}) has {floors.Count} floors; GAM takes {MaxSubrules} per rule, so only the first {MaxSubrules} are synced.");
                floors = floors.Take(MaxSubrules).ToList();
            }
            rules.Add(new PlannedRule($"{NamePrefix}{tierCode} {device}", tierCode, device,
                isDefault ? [] : [.. tier.Countries.Order()], isDefault ? listed : [], floors));
        }
        if (rules.Count > MaxRules) problems.Add($"GAM takes {MaxRules} pricing rules; the plan has {rules.Count}.");
        return new PricingPlan(rules, problems);
    }

    private static AdSize? ParseSize(string size)
    {
        if (size == "*") return null;
        var parts = size.Split('x');
        return new AdSize(int.Parse(parts[0]), int.Parse(parts[1]));
    }
}
