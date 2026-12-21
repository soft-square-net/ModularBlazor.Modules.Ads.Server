using System.Text.RegularExpressions;
using ModularBlazor.Modules.Ads.Server.Core.Settings;

namespace ModularBlazor.Modules.Ads.Server.Core.House;

public static class HouseEventTypes
{
    public const string Shown = "shown";
    public const string Click = "click";

    /// <summary>The house bid won the Prebid auction.</summary>
    public const string Won = "won";

    /// <summary>The house bid took part in the Prebid auction and lost.</summary>
    public const string Lost = "lost";
}

/// <summary>
/// One counter of the house ads, per day, campaign, creative, country tier and slot: how often a creative was shown
/// and clicked. Aggregated on write. No viewer data of any kind is kept: no address, no id, no country, only the tier.
/// </summary>
public sealed class HouseStat : AggregateRoot<int>, ITenantOwned
{
    public const int SlotMaxLength = 40;

    /// <summary>The slot of an event that names no slot type the settings know.</summary>
    public const string OtherSlot = "other";

    private HouseStat() { } // EF Core

    public HouseStat(HouseStatKey key)
    {
        (Day, CampaignId, CreativeId, Tier, Slot) = (key.Day, key.CampaignId, key.CreativeId, key.Tier, key.Slot);
    }

    public string TenantId { get; set; } = "";

    /// <summary>The UTC day as <c>yyyyMMdd</c>.</summary>
    public int Day { get; private set; }

    public int CampaignId { get; private set; }
    public int CreativeId { get; private set; }
    public string Tier { get; private set; } = "";

    /// <summary>The slot type's code (<see cref="OtherSlot"/> for an id the settings do not know).</summary>
    public string Slot { get; private set; } = "";

    public long Shown { get; private set; }
    public long Clicks { get; private set; }

    /// <summary>Auctions the house bid won (a won bid is shown later, and counted in <see cref="Shown"/> when it is).</summary>
    public long Won { get; private set; }

    /// <summary>Auctions the house bid took part in and lost.</summary>
    public long Lost { get; private set; }

    public void Add(long shown, long clicks, long won = 0, long lost = 0)
    {
        Shown += shown;
        Clicks += clicks;
        Won += won;
        Lost += lost;
    }

    public HouseStatKey Key => new(Day, CampaignId, CreativeId, Tier, Slot);
}

public readonly record struct HouseStatKey(int Day, int CampaignId, int CreativeId, string Tier, string Slot);

/// <summary>What the browser reports: a creative was shown, clicked, won or lost an auction in a slot.</summary>
public sealed record HouseEvent(string Type, int Creative, string Slot);

public static partial class HouseEvents
{
    public const int MaxEvents = 20;

    /// <summary>
    /// The slot type a page's slot id stands for: the id itself when it is a slot type's code, <c>{code}-{n}</c> (an
    /// in-article slot) for that code, else <see cref="HouseStat.OtherSlot"/>. A page cannot make new counter rows
    /// with made-up slot ids.
    /// </summary>
    public static string SlotTypeOf(AdsSettings settings, string? slot)
    {
        var id = slot?.Trim() ?? "";
        if (settings.Slots.Any(s => s.Code == id)) return id;
        var match = NumberedSlot().Match(id);
        return match.Success && settings.Slots.Any(s => s.Code == match.Groups[1].Value) ? match.Groups[1].Value : HouseStat.OtherSlot;
    }

    [GeneratedRegex("^([a-z0-9-]{1,40})-[0-9]{1,3}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex NumberedSlot();
}

public sealed class HouseStatByKeySpec : SingleResultSpecification<HouseStat>
{
    public HouseStatByKeySpec(HouseStatKey k) =>
        Query.Where(s => s.Day == k.Day && s.CampaignId == k.CampaignId && s.CreativeId == k.CreativeId && s.Tier == k.Tier && s.Slot == k.Slot);
}

public sealed class HouseStatsOfCampaignRangeSpec : Specification<HouseStat>
{
    public HouseStatsOfCampaignRangeSpec(int campaignId, int fromDay, int toDay) =>
        Query.AsNoTracking().Where(s => s.CampaignId == campaignId && s.Day >= fromDay && s.Day <= toDay)
            .OrderBy(s => s.Day).ThenBy(s => s.CreativeId);
}

public sealed class HouseStatsOfCampaignsSpec : Specification<HouseStat>
{
    public HouseStatsOfCampaignsSpec(IReadOnlyCollection<int> campaignIds) =>
        Query.AsNoTracking().Where(s => campaignIds.Contains(s.CampaignId));
}
