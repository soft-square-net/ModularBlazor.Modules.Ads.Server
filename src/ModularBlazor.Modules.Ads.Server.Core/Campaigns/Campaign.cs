using System.Globalization;
using System.Text.Json;
using ModularBlazor.Modules.Ads.Server.Core.Settings;

namespace ModularBlazor.Modules.Ads.Server.Core.Campaigns;

/// <summary>How a campaign is sold. There is no price per click.</summary>
public static class PricingModels
{
    /// <summary>Per thousand views, priced per country tier; competes in the auction.</summary>
    public const string Cpm = "cpm";

    /// <summary>A flat price for the period; always wins the slots it booked.</summary>
    public const string Sponsorship = "sponsorship";
}

public static class CampaignStatuses
{
    public const string Active = "active";

    /// <summary>Not shown; a sponsorship keeps its booking.</summary>
    public const string Paused = "paused";

    /// <summary>Not shown; a sponsorship's booking is free again.</summary>
    public const string Cancelled = "cancelled";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { Active, Paused, Cancelled };
}

/// <summary>The price per thousand views in one country tier, in that tier's currency.</summary>
public sealed record TierPrice
{
    public string Tier { get; init; } = "";
    public decimal Amount { get; init; }
    public string Currency { get; init; } = "";
}

/// <summary>Where a campaign is shown. An empty list means all of them.</summary>
public sealed record CampaignTargeting
{
    public IReadOnlyList<string> SlotTypes { get; init; } = [];

    /// <summary>Section keys (taxonomy term ids).</summary>
    public IReadOnlyList<string> Sections { get; init; } = [];

    /// <summary>Country tier codes. A CPM campaign with none runs in the tiers it has a price for.</summary>
    public IReadOnlyList<string> Tiers { get; init; } = [];

    /// <summary>Two-letter language codes.</summary>
    public IReadOnlyList<string> Languages { get; init; } = [];

    /// <summary><c>mobile</c>, <c>desktop</c>.</summary>
    public IReadOnlyList<string> Devices { get; init; } = [];
}

/// <summary>What an editor enters about a campaign. Days are <c>yyyy-MM-dd</c>, both included.</summary>
public sealed record CampaignData
{
    public int AdvertiserId { get; init; }
    public string Name { get; init; } = "";
    public string Pricing { get; init; } = PricingModels.Cpm;
    public string From { get; init; } = "";
    public string To { get; init; } = "";

    /// <summary>CPM campaigns only.</summary>
    public IReadOnlyList<TierPrice> Prices { get; init; } = [];

    /// <summary>Sponsorships only: the price of the whole period.</summary>
    public decimal? FlatPrice { get; init; }
    public string? FlatCurrency { get; init; }

    public CampaignTargeting Targeting { get; init; } = new();

    /// <summary>CPM campaigns only: the views wanted over the whole period.</summary>
    public long? ImpressionGoal { get; init; }

    /// <summary>Spread the goal evenly over the days.</summary>
    public bool EvenPacing { get; init; }

    public string Status { get; init; } = CampaignStatuses.Active;

    public const int NameMaxLength = 120;
    public const int MaxSections = 200;
    public const decimal MaxCpmPrice = 100_000m;
    public const decimal MaxFlatPrice = 1_000_000_000m;
    public const long MaxImpressionGoal = 10_000_000_000;
    public const string Usd = "USD";

    /// <summary>Trimmed, without repeats; "*" among the sections means every section.</summary>
    public CampaignData Normalized()
    {
        var targeting = Targeting ?? new CampaignTargeting();
        var sections = Clean(targeting.Sections);
        return this with
        {
            Name = Name?.Trim() ?? "", Pricing = Pricing?.Trim() ?? "", From = From?.Trim() ?? "", To = To?.Trim() ?? "",
            Prices = [.. (Prices ?? []).Where(p => p is not null).Select(p => p with { Tier = p.Tier?.Trim() ?? "", Currency = p.Currency?.Trim().ToUpperInvariant() ?? "" })],
            FlatCurrency = Text.OrNull(FlatCurrency)?.ToUpperInvariant(),
            Status = Status?.Trim() ?? "",
            Targeting = new CampaignTargeting
            {
                SlotTypes = Clean(targeting.SlotTypes), Sections = sections.Contains(SectionRule.AnySection) ? [] : sections,
                Tiers = Clean(targeting.Tiers), Languages = [.. Clean(targeting.Languages).Select(l => l.ToLowerInvariant()).Distinct()],
                Devices = Clean(targeting.Devices)
            }
        };

        static List<string> Clean(IReadOnlyList<string>? values) =>
            [.. (values ?? []).Select(v => v?.Trim() ?? "").Where(v => v.Length > 0).Distinct(StringComparer.Ordinal)];
    }

    /// <summary>Every rule broken, against the tenant's current slot types, tiers and exchange rates. Call on <see cref="Normalized"/> data.</summary>
    public IReadOnlyList<string> Validate(AdsSettings settings)
    {
        var errors = new List<string>();
        if (Name.Length is 0 or > NameMaxLength) errors.Add($"The campaign needs a name of at most {NameMaxLength} characters.");
        if (!CampaignStatuses.All.Contains(Status)) errors.Add("A campaign is active, paused or cancelled.");

        var from = Days.Parse(From);
        var to = Days.Parse(To);
        if (from is null) errors.Add("Give the first day as yyyy-MM-dd.");
        if (to is null) errors.Add("Give the last day as yyyy-MM-dd.");
        if (from is { } first && to is { } last && last < first) errors.Add("The last day is not before the first day.");

        var slots = settings.Slots.Select(s => s.Code).ToHashSet(StringComparer.Ordinal);
        var tiers = settings.Tiers.ToDictionary(t => t.Code, StringComparer.Ordinal);
        foreach (var slot in Targeting.SlotTypes.Where(s => !slots.Contains(s))) errors.Add($"Unknown slot type '{slot}'.");
        foreach (var section in Targeting.Sections.Where(s => !Patterns.Section().IsMatch(s))) errors.Add($"Section '{section}' is not a term id.");
        foreach (var tier in Targeting.Tiers.Where(t => !tiers.ContainsKey(t))) errors.Add($"Unknown country tier '{tier}'.");
        foreach (var language in Targeting.Languages.Where(l => !Patterns.Language().IsMatch(l))) errors.Add($"'{language}' is not a two-letter language code.");
        foreach (var device in Targeting.Devices.Where(d => d is not (FloorDevices.Mobile or FloorDevices.Desktop))) errors.Add($"'{device}' is not mobile or desktop.");
        if (Targeting.Sections.Count > MaxSections) errors.Add($"At most {MaxSections} sections.");

        if (Pricing == PricingModels.Cpm) ValidateCpm(settings, tiers, errors);
        else if (Pricing == PricingModels.Sponsorship) ValidateSponsorship(settings, errors);
        else errors.Add("A campaign is priced per thousand views (cpm) or as a sponsorship.");
        return errors;
    }

    private void ValidateCpm(AdsSettings settings, Dictionary<string, CountryTier> tiers, List<string> errors)
    {
        if (FlatPrice is not null) errors.Add("A CPM campaign has a price per tier, not a flat price.");
        if (Prices.Count == 0) errors.Add("Give the price per thousand views for at least one country tier.");
        foreach (var repeated in Prices.GroupBy(p => p.Tier, StringComparer.Ordinal).Where(g => g.Count() > 1))
            errors.Add($"The tier '{repeated.Key}' has more than one price.");
        foreach (var price in Prices)
        {
            if (!tiers.TryGetValue(price.Tier, out var tier))
            {
                errors.Add($"A price names the unknown country tier '{price.Tier}'.");
                continue;
            }
            if (price.Amount <= 0 || price.Amount > MaxCpmPrice) errors.Add($"Tier '{price.Tier}': the price is above 0 and at most {MaxCpmPrice:0}.");
            else if (decimal.Round(price.Amount, 3) != price.Amount) errors.Add($"Tier '{price.Tier}': at most three decimals.");
            if (price.Currency != tier.Currency) errors.Add($"Tier '{price.Tier}' is priced in {tier.Currency}, not '{price.Currency}'.");
            else if (!HasRate(settings, tier.Currency))
                errors.Add($"Tier '{price.Tier}': add an exchange rate for {tier.Currency} in the header bidding settings.");
            if (Targeting.Tiers.Count > 0 && !Targeting.Tiers.Contains(price.Tier)) errors.Add($"Tier '{price.Tier}' has a price but is not targeted.");
        }
        foreach (var tier in Targeting.Tiers.Where(t => tiers.ContainsKey(t) && Prices.All(p => p.Tier != t)))
            errors.Add($"Tier '{tier}' is targeted but has no price.");
        if (ImpressionGoal is < 1 or > MaxImpressionGoal) errors.Add($"The impression goal is 1 to {MaxImpressionGoal}.");
        if (EvenPacing && ImpressionGoal is null) errors.Add("Even pacing needs an impression goal.");
    }

    private void ValidateSponsorship(AdsSettings settings, List<string> errors)
    {
        if (Prices.Count > 0) errors.Add("A sponsorship has one flat price, not prices per tier.");
        if (FlatPrice is not { } price || price <= 0 || price > MaxFlatPrice) errors.Add("A sponsorship needs a flat price above 0.");
        else if (decimal.Round(price, 3) != price) errors.Add("The flat price has at most three decimals.");
        if (FlatCurrency is not { } currency || !(settings.Tiers.Any(t => t.Currency == currency) || HasRate(settings, currency)))
            errors.Add("The flat price is in USD, a tier's currency or a currency with an exchange rate.");
        if (ImpressionGoal is not null || EvenPacing) errors.Add("A sponsorship has no impression goal: it always wins what it booked.");
    }

    private static bool HasRate(AdsSettings settings, string currency) =>
        currency == Usd || settings.Prebid.Rates.Any(r => r.Currency == currency);
}

/// <summary>Days as the API writes them and as the database keeps them (<c>yyyyMMdd</c> as a number).</summary>
public static class Days
{
    public static int? Parse(string? day) =>
        DateOnly.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d.Year * 10000 + d.Month * 100 + d.Day
            : null;

    public static string Write(int day) =>
        string.Create(CultureInfo.InvariantCulture, $"{day / 10000:0000}-{day / 100 % 100:00}-{day % 100:00}");
}

/// <summary>
/// A house campaign: an advertiser's ads for a period, priced per thousand views (CPM) or as a flat sponsorship. The
/// dates, the pricing model and the status are columns (serving asks for them); prices and targeting are JSON text.
/// </summary>
public sealed class Campaign : AggregateRoot<int>, ITenantOwned
{
    private Campaign() { } // EF Core

    public string TenantId { get; set; } = "";

    /// <summary>One more on every save; a save based on an older one is refused.</summary>
    public int Version { get; private set; }

    public int AdvertiserId { get; private set; }
    public string Name { get; private set; } = "";
    public string Pricing { get; private set; } = PricingModels.Cpm;
    public string Status { get; private set; } = CampaignStatuses.Active;

    /// <summary>First day, as yyyyMMdd.</summary>
    public int FromDay { get; private set; }

    /// <summary>Last day (included), as yyyyMMdd.</summary>
    public int ToDay { get; private set; }

    public decimal? FlatPrice { get; private set; }
    public string? FlatCurrency { get; private set; }
    public long? ImpressionGoal { get; private set; }
    public bool EvenPacing { get; private set; }

    /// <summary>The prices and targeting, as JSON.</summary>
    public string Terms { get; private set; } = "";

    public string UpdatedBy { get; private set; } = "";
    public DateTimeOffset UpdatedAt { get; private set; }

    private sealed record StoredTerms(IReadOnlyList<TierPrice> Prices, CampaignTargeting Targeting);

    public static Campaign Create(CampaignData data, AdsSettings settings, string by, DateTimeOffset now)
    {
        var campaign = new Campaign();
        campaign.Change(data, settings, by, now);
        return campaign;
    }

    public void Change(CampaignData data, AdsSettings settings, string by, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(by)) throw new DomainException("A change needs who made it.");
        var clean = data.Normalized();
        var problems = clean.Validate(settings);
        if (problems.Count > 0) throw new DomainException(string.Join(" ", problems));
        (AdvertiserId, Name, Pricing, Status) = (clean.AdvertiserId, clean.Name, clean.Pricing, clean.Status);
        (FromDay, ToDay) = (Days.Parse(clean.From)!.Value, Days.Parse(clean.To)!.Value);
        (FlatPrice, FlatCurrency) = clean.Pricing == PricingModels.Sponsorship ? (clean.FlatPrice, clean.FlatCurrency) : (null, null);
        (ImpressionGoal, EvenPacing) = (clean.ImpressionGoal, clean.EvenPacing);
        Terms = JsonSerializer.Serialize(new StoredTerms(clean.Prices, clean.Targeting), AdsSettingsJson.Options);
        (UpdatedBy, UpdatedAt) = (by, now);
        Version++;
    }

    public CampaignData Data()
    {
        var terms = JsonSerializer.Deserialize<StoredTerms>(Terms, AdsSettingsJson.Options)!;
        return new CampaignData
        {
            AdvertiserId = AdvertiserId, Name = Name, Pricing = Pricing, From = Days.Write(FromDay), To = Days.Write(ToDay),
            Prices = terms.Prices, FlatPrice = FlatPrice, FlatCurrency = FlatCurrency, Targeting = terms.Targeting,
            ImpressionGoal = ImpressionGoal, EvenPacing = EvenPacing, Status = Status
        };
    }
}

/// <summary>What a sponsorship books: days of slot types in sections.</summary>
public sealed record Booking(int FromDay, int ToDay, IReadOnlyList<string> SlotTypes, IReadOnlyList<string> Sections)
{
    public static Booking Of(CampaignData data)
    {
        var clean = data.Normalized();
        return new(Days.Parse(clean.From) ?? 0, Days.Parse(clean.To) ?? 0, clean.Targeting.SlotTypes, clean.Targeting.Sections);
    }

    /// <summary>A shared day, slot type and section. An empty list is every one, so it shares with any.</summary>
    public bool Clashes(Booking other) =>
        FromDay <= other.ToDay && other.FromDay <= ToDay
        && Share(SlotTypes, other.SlotTypes) && Share(Sections, other.Sections);

    private static bool Share(IReadOnlyList<string> a, IReadOnlyList<string> b) =>
        a.Count == 0 || b.Count == 0 || a.Intersect(b, StringComparer.Ordinal).Any();
}

/// <summary>
/// One per tenant: every save of a sponsorship changes it in the same transaction, so of two saves that checked the
/// bookings at the same time only one succeeds (the version is a concurrency token).
/// </summary>
public sealed class BookingLedger : AggregateRoot<int>, ITenantOwned
{
    public string TenantId { get; set; } = "";
    public int Version { get; private set; }
    public void Touch() => Version++;
}

public sealed class BookingLedgerSpec : SingleResultSpecification<BookingLedger>
{
}

public sealed class CampaignByIdSpec : SingleResultSpecification<Campaign>
{
    public CampaignByIdSpec(int id) => Query.Where(c => c.Id == id);
}

public sealed class CampaignSearchSpec : Specification<Campaign>
{
    public CampaignSearchSpec(int? advertiserId, string? text, int skip, int take, bool count = false)
    {
        Query.AsNoTracking();
        if (advertiserId is { } advertiser) Query.Where(c => c.AdvertiserId == advertiser);
        if (!string.IsNullOrWhiteSpace(text))
        {
            var t = text.Trim();
            Query.Where(c => c.Name.Contains(t));
        }
        if (!count) Query.OrderByDescending(c => c.Id).Skip(skip).Take(take);
    }
}

/// <summary>The sponsorships holding a booking on any day of the period (not the cancelled ones, not itself).</summary>
public sealed class BookedSponsorshipsSpec : Specification<Campaign>
{
    public BookedSponsorshipsSpec(int fromDay, int toDay, int exceptId) =>
        Query.AsNoTracking().Where(c => c.Pricing == PricingModels.Sponsorship && c.Status != CampaignStatuses.Cancelled
            && c.FromDay <= toDay && c.ToDay >= fromDay && c.Id != exceptId);
}
