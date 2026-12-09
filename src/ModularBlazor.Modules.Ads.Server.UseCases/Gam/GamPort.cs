using ModularBlazor.Modules.Ads.Server.Core.Settings;

namespace ModularBlazor.Modules.Ads.Server.UseCases.Gam;

/// <summary>
/// A unified pricing rule as the sync sees it: geo targeting (GAM geo resource names), one device category or none,
/// and the floors (subrules). Lists are kept sorted, so two specs compare by value.
/// </summary>
public sealed record GamRuleSpec(string DisplayName, IReadOnlyList<string> TargetedGeos, IReadOnlyList<string> ExcludedGeos,
    string? DeviceCategory, IReadOnlyList<GamFloor> Floors)
{
    public bool SameAs(GamRuleSpec other) =>
        DisplayName == other.DisplayName
        && TargetedGeos.Order().SequenceEqual(other.TargetedGeos.Order())
        && ExcludedGeos.Order().SequenceEqual(other.ExcludedGeos.Order())
        && DeviceCategory == other.DeviceCategory
        && Floors.OrderBy(f => f.Key).SequenceEqual(other.Floors.OrderBy(f => f.Key));
}

/// <summary>A floor (subrule): format DISPLAY or VIDEO, a size or every size, the minimum CPM in USD.</summary>
public sealed record GamFloor(string Format, AdSize? Size, decimal CpmUsd)
{
    public string Key => $"{Format}/{Size?.ToString() ?? "*"}/{CpmUsd:0.00}";
}

/// <summary>A rule stored in GAM. <see cref="Status"/>: ACTIVE, INACTIVE or ARCHIVED.</summary>
public sealed record GamRule(string Name, string Status, GamRuleSpec Spec);

/// <summary>
/// Google Ad Manager's unified pricing rules (REST API, networks.pricingRules) and the lookups the sync needs.
/// Implemented in Infrastructure over HTTP with the service account key from host configuration.
/// </summary>
public interface IGamPricingRules
{
    /// <summary>The network's rules whose display name starts with <paramref name="prefix"/> (the sync's own).</summary>
    Task<IReadOnlyList<GamRule>> ListAsync(string network, string prefix, CancellationToken ct);

    /// <summary>GAM geo resource names of countries, by ISO code; a code GAM does not know is left out.</summary>
    Task<IReadOnlyDictionary<string, string>> CountriesAsync(string network, IReadOnlyCollection<string> isoCodes, CancellationToken ct);

    /// <summary>The network's device categories: display name (Desktop, Smartphone, Tablet, …) → resource name.</summary>
    Task<IReadOnlyDictionary<string, string>> DeviceCategoriesAsync(string network, CancellationToken ct);

    /// <summary>Creates a rule; returns its resource name.</summary>
    Task<string> CreateAsync(string network, GamRuleSpec spec, CancellationToken ct);

    Task UpdateAsync(string name, GamRuleSpec spec, CancellationToken ct);

    Task ActivateAsync(string network, IReadOnlyList<string> names, CancellationToken ct);

    Task DeactivateAsync(string network, IReadOnlyList<string> names, CancellationToken ct);
}

/// <summary>A call to GAM failed (the message is safe to show: never the key or a token).</summary>
public sealed class GamException(string message) : Exception(message);
