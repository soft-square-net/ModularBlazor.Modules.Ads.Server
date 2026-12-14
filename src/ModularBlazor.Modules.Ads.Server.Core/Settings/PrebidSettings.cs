using System.Text.Json;
using System.Text.RegularExpressions;

namespace ModularBlazor.Modules.Ads.Server.Core.Settings;

/// <summary>
/// Header bidding (G2): Prebid.js in the browser and our own Prebid Server (PBS), the price buckets of the winning
/// bids, the bidders and their parameters, and the exchange rates. Off by default; a document saved before G2 has
/// none of this and reads as off.
/// </summary>
public sealed record PrebidSettings
{
    public bool Enabled { get; init; }

    /// <summary>Our Prebid Server's public address (<c>https://pbs.example.com</c>); needed for server bidders.</summary>
    public string? PbsUrl { get; init; }

    /// <summary>The account id PBS looks stored requests up by.</summary>
    public string AccountId { get; init; } = "ads";

    /// <summary>The browser's auction timeout in ms (starting value 800).</summary>
    public int TimeoutMs { get; init; } = 800;

    /// <summary>Prebid Server's timeout in ms (the request's <c>tmax</c>, sent in the page config); it sits 200–300 ms below <see cref="TimeoutMs"/> so its answer still arrives.</summary>
    public int PbsTimeoutMs { get; init; } = 550;

    /// <summary>After this many ms GAM is called with whatever bids arrived (or none).</summary>
    public int FailsafeMs { get; init; } = 3000;

    /// <summary>The request header the CDN puts the viewer's country in, e.g. <c>CF-IPCountry</c>.</summary>
    public string GeoHeader { get; init; } = "CF-IPCountry";

    /// <summary>How many of 100 page views send their auction summary (1–100).</summary>
    public int AnalyticsSamplePercent { get; init; } = 10;

    /// <summary>Price granularity of the winning bid's key-value, ascending; also the GAM line items.</summary>
    public IReadOnlyList<PriceBucket> Buckets { get; init; } =
        [new(3m, 0.01m), new(8m, 0.05m), new(20m, 0.5m)];

    public IReadOnlyList<Bidder> Bidders { get; init; } = [];

    /// <summary>What bidders are told about the page: IAB categories per section, and the post's tags (H1).</summary>
    public ContextualSettings Contextual { get; init; } = new();

    /// <summary>Deals (H2): SSP deals the bidders answer with, and direct Google Ad Manager deals kept as a registry.</summary>
    public IReadOnlyList<Deal> Deals { get; init; } = [];

    /// <summary>Whether the price floors also apply to deal bids. Off by default: buyers expect their deal price to hold.</summary>
    public bool EnforceDealFloors { get; init; }

    /// <summary>User ID modules (H3): first-party IDs for bidders, only with the viewer's consent. All off by default.</summary>
    public IReadOnlyList<UserIdProvider> UserIds { get; init; } = [];

    /// <summary>Units of a currency per 1 USD, for the Prebid currency file. SAR and AED are pegs; KWD and EGP are set by an admin.</summary>
    public IReadOnlyList<ExchangeRate> Rates { get; init; } =
    [
        new("SAR", 3.75m), new("AED", 3.6725m), new("KWD", 0.31m), new("EGP", 50m)
    ];

    public const int MaxBidders = 20;
    public const int MaxBuckets = 10;
    public const int MaxParamsLength = 4000;

    public IEnumerable<string> Validate(IReadOnlySet<string> slotCodes)
    {
        if (PbsUrl is { Length: > 0 } url && !(Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http" && uri.AbsolutePath == "/" && uri.Query.Length == 0))
            yield return "Prebid Server's address is an http(s) origin like https://pbs.example.com.";
        if (!Patterns.AccountId().IsMatch(AccountId)) yield return "The Prebid account id is letters, digits, - and _ (at most 40).";
        if (TimeoutMs is < 100 or > 5000) yield return "The bidder timeout is 100–5000 ms.";
        if (FailsafeMs is < 500 or > 10000) yield return "The failsafe is 500–10000 ms.";
        if (PbsTimeoutMs is < 50 or > 5000) yield return "Prebid Server's timeout is 50–5000 ms.";
        if (PbsTimeoutMs >= TimeoutMs) yield return "Prebid Server's timeout must be below the bidder timeout, so its answer arrives in time.";
        if (TimeoutMs >= FailsafeMs) yield return "The bidder timeout must be below the failsafe.";
        if (!Patterns.HeaderName().IsMatch(GeoHeader)) yield return "The country header is a header name like CF-IPCountry.";
        if (AnalyticsSamplePercent is < 1 or > 100) yield return "The analytics sample is 1–100 %.";

        if (Buckets.Count is 0 or > MaxBuckets) yield return $"Between 1 and {MaxBuckets} price buckets.";
        var previous = 0m;
        foreach (var bucket in Buckets)
        {
            if (bucket.Increment is < 0.01m or > 5m || decimal.Round(bucket.Increment, 2) != bucket.Increment)
                yield return $"Price bucket up to {bucket.Max}: the step is 0.01–5 with at most two decimals.";
            if (bucket.Max <= previous || bucket.Max > 100m)
                yield return $"Price buckets rise: '{bucket.Max}' must be above {previous} and at most 100.";
            else if (bucket.Increment > 0 && decimal.Round((bucket.Max - previous) / bucket.Increment, 6) % 1 != 0)
                yield return $"Price bucket up to {bucket.Max}: the step {bucket.Increment} must fit the range from {previous}.";
            previous = bucket.Max;
        }

        if (Bidders.Count > MaxBidders) yield return $"At most {MaxBidders} bidders.";
        foreach (var code in Bidders.GroupBy(b => b.Code, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key))
            yield return $"The bidder '{code}' appears more than once.";
        foreach (var bidder in Bidders)
            foreach (var problem in bidder.Validate(slotCodes)) yield return problem;
        if (Enabled && !Bidders.Any(b => b.Enabled)) yield return "Header bidding can be on only with at least one enabled bidder.";
        if (Enabled && Bidders.Any(b => b.Enabled && b.Mode == BidderModes.Server) && string.IsNullOrWhiteSpace(PbsUrl))
            yield return "A server bidder needs Prebid Server's address.";

        foreach (var problem in Contextual.Validate()) yield return problem;

        foreach (var id in UserIds.GroupBy(u => u.Name, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key))
            yield return $"The user ID '{id}' appears more than once.";
        foreach (var provider in UserIds)
            foreach (var problem in provider.Validate()) yield return problem;

        if (Deals.Count > Deal.MaxDeals) yield return $"At most {Deal.MaxDeals} deals.";
        foreach (var id in Deals.GroupBy(d => d.Id, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key))
            yield return $"The deal '{id}' appears more than once.";
        var bidderCodes = Bidders.Select(b => b.Code).ToHashSet(StringComparer.Ordinal);
        foreach (var deal in Deals)
            foreach (var problem in deal.Validate(slotCodes, bidderCodes)) yield return problem;

        foreach (var rate in Rates)
            if (!Patterns.Currency().IsMatch(rate.Currency) || rate.Currency == "USD" || rate.PerUsd is <= 0 or > 100000m)
                yield return $"Exchange rate '{rate.Currency}': a currency code other than USD and a rate above 0.";
        foreach (var code in Rates.GroupBy(r => r.Currency, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key))
            yield return $"The exchange rate '{code}' appears more than once.";
    }

    /// <summary>The price bucket's step for a CPM, or the last bucket's step above the last bucket.</summary>
    public decimal StepFor(decimal cpm) =>
        (Buckets.FirstOrDefault(b => cpm <= b.Max) ?? Buckets[^1]).Increment;
}

/// <summary>Bids up to <see cref="Max"/> USD (above the previous bucket) are rounded down to a multiple of <see cref="Increment"/>.</summary>
public sealed record PriceBucket(decimal Max, decimal Increment);

public static class BidderModes
{
    /// <summary>Called from our Prebid Server (keeps phones light; the only way to bid on AMP).</summary>
    public const string Server = "server";

    /// <summary>Called from the browser, for bidders that need it (cookie sync, or no server adapter).</summary>
    public const string Browser = "browser";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { Server, Browser };
}

/// <summary>A header-bidding partner: Prebid's bidder code and its parameters per slot type.</summary>
public sealed record Bidder
{
    public string Code { get; init; } = "";
    public bool Enabled { get; init; } = true;
    public string Mode { get; init; } = BidderModes.Server;

    /// <summary>
    /// Whether this server bidder gets its deals in the request (<c>imp.pmp.deals</c>, no price): the page config marks them
    /// and the browser puts them on the bidder's ad units, which Prebid Server merges into that bidder's imp only.
    /// Off: most SSPs attach deals on their side.
    /// </summary>
    public bool SendDeals { get; init; }

    /// <summary>Per slot type code (or <c>*</c> for all): the bidder's <c>params</c> as a JSON object.</summary>
    public IReadOnlyDictionary<string, string> Params { get; init; } = new Dictionary<string, string>();

    public IEnumerable<string> Validate(IReadOnlySet<string> slotCodes)
    {
        if (!Patterns.BidderCode().IsMatch(Code)) yield return $"Bidder code '{Code}': lower-case letters and digits (Prebid's code).";
        if (!BidderModes.All.Contains(Mode)) yield return $"Bidder '{Code}': mode is server or browser.";
        foreach (var (slot, json) in Params)
        {
            if (slot != "*" && !slotCodes.Contains(slot)) yield return $"Bidder '{Code}': parameters for an unknown slot type '{slot}'.";
            if (json.Length > PrebidSettings.MaxParamsLength) yield return $"Bidder '{Code}': parameters of '{slot}' are at most {PrebidSettings.MaxParamsLength} characters.";
            else if (!IsJsonObject(json)) yield return $"Bidder '{Code}': the parameters of '{slot}' are not a JSON object.";
        }
    }

    /// <summary>The parameters for a slot type: its own, else the <c>*</c> ones, else none.</summary>
    public string? ParamsFor(string slotCode) =>
        Params.TryGetValue(slotCode, out var own) ? own : Params.TryGetValue("*", out var any) ? any : null;

    private static bool IsJsonObject(string json)
    {
        try { return JsonDocument.Parse(json).RootElement.ValueKind == JsonValueKind.Object; }
        catch (JsonException) { return false; }
    }
}

public sealed record ExchangeRate(string Currency, decimal PerUsd);

/// <summary>
/// Contextual signals for bidders (OpenRTB <c>site.content</c>): the language, the post's tags as keywords, and IAB
/// Content Taxonomy 3.0 category ids per section (the admin's map). Off sends nothing.
/// </summary>
public sealed record ContextualSettings
{
    public const int MaxSections = 200;
    public const int MaxCategoriesPerSection = 8;

    /// <summary>OpenRTB <c>cattax</c> value for IAB Content Taxonomy 3.0.</summary>
    public const int CatTax = 7;

    public bool Enabled { get; init; }

    /// <summary>Section key (<see cref="SectionRule.AnySection"/> = every section) → IAB Content Taxonomy 3.0 ids (numbers).</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> SectionCategories { get; init; } =
        new Dictionary<string, IReadOnlyList<string>>();

    public IEnumerable<string> Validate()
    {
        if (SectionCategories.Count > MaxSections) yield return $"At most {MaxSections} sections in the signals map.";
        foreach (var (section, ids) in SectionCategories)
        {
            if (section != SectionRule.AnySection && !Patterns.Section().IsMatch(section))
                yield return $"Signals: '{section}' is not a section key.";
            if (ids.Count > MaxCategoriesPerSection) yield return $"Signals: section '{section}' has at most {MaxCategoriesPerSection} categories.";
            foreach (var id in ids)
                if (!Patterns.IabCategory().IsMatch(id)) yield return $"Signals: '{id}' is not an IAB category id (digits, at most 4).";
        }
    }

    /// <summary>The categories of a section: its own, else the <c>*</c> ones, else none.</summary>
    public IReadOnlyList<string> CategoriesFor(string? section) =>
        section is { Length: > 0 } && SectionCategories.TryGetValue(section, out var own) ? own
        : SectionCategories.TryGetValue(SectionRule.AnySection, out var any) ? any : [];
}

public static class DealKinds
{
    /// <summary>A deal an SSP answers with through header bidding (<c>hb_deal</c>).</summary>
    public const string Ssp = "ssp";

    /// <summary>A Programmatic Guaranteed or Preferred deal made directly in Google Ad Manager (a registry: GAM delivers it).</summary>
    public const string Direct = "direct";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { Ssp, Direct };
}

/// <summary>
/// A deal. <see cref="DealId"/> is what the SSP or GAM calls it. For an SSP deal, <see cref="Bidder"/> says whose, and
/// <see cref="CpmUsd"/> is the agreed price (the deal line item's rate). A direct deal has no bidder; it only keeps
/// its slots and sections free of house campaigns and ranks above the header-bidding line items in the plan.
/// Empty <see cref="SlotTypes"/> or <see cref="Sections"/> mean all of them.
/// </summary>
public sealed record Deal
{
    public const int MaxDeals = 200;

    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Kind { get; init; } = DealKinds.Ssp;
    public string? Bidder { get; init; }
    public string DealId { get; init; } = "";
    public decimal CpmUsd { get; init; }
    public IReadOnlyList<string> SlotTypes { get; init; } = [];
    public IReadOnlyList<string> Sections { get; init; } = [];

    /// <summary>First and last day (<c>yyyy-MM-dd</c>, UTC, inclusive); empty = no limit.</summary>
    public string? From { get; init; }
    public string? To { get; init; }
    public bool Enabled { get; init; } = true;

    public IEnumerable<string> Validate(IReadOnlySet<string> slotCodes, IReadOnlySet<string> bidderCodes)
    {
        if (!Patterns.Code().IsMatch(Id)) yield return $"Deal '{Id}': the id is lower-case letters, digits and - (at most 40).";
        if (Name.Length > 80) yield return $"Deal '{Id}': the name is at most 80 characters.";
        if (!DealKinds.All.Contains(Kind)) yield return $"Deal '{Id}': the kind is ssp or direct.";
        if (!Patterns.DealId().IsMatch(DealId)) yield return $"Deal '{Id}': the deal id is letters, digits and _ . : - (at most 64).";
        if (CpmUsd is < 0 or > FloorRule.MaxCpm) yield return $"Deal '{Id}': the price is 0–{FloorRule.MaxCpm} USD.";
        if (Kind == DealKinds.Ssp && (Bidder is null || !bidderCodes.Contains(Bidder)))
            yield return $"Deal '{Id}': an SSP deal needs a configured bidder.";
        foreach (var slot in SlotTypes.Where(s => !slotCodes.Contains(s))) yield return $"Deal '{Id}': unknown slot type '{slot}'.";
        foreach (var section in Sections.Where(s => s != SectionRule.AnySection && !Patterns.Section().IsMatch(s)))
            yield return $"Deal '{Id}': '{section}' is not a section key.";
        var from = ParseDay(From);
        var to = ParseDay(To);
        if (From is { Length: > 0 } && from is null) yield return $"Deal '{Id}': the first day is yyyy-MM-dd.";
        if (To is { Length: > 0 } && to is null) yield return $"Deal '{Id}': the last day is yyyy-MM-dd.";
        if (from is { } f && to is { } t && t < f) yield return $"Deal '{Id}': the last day is before the first.";
    }

    /// <summary>Whether the deal runs on this UTC day (enabled and within its dates).</summary>
    public bool ActiveOn(DateOnly day) =>
        Enabled && (ParseDay(From) is not { } from || day >= from) && (ParseDay(To) is not { } to || day <= to);

    /// <summary>Whether the deal covers a slot type on a section (empty lists cover all).</summary>
    public bool Covers(string slotType, string? section) =>
        (SlotTypes.Count == 0 || SlotTypes.Contains(slotType))
        && (Sections.Count == 0 || Sections.Contains(SectionRule.AnySection) || (section is not null && Sections.Contains(section)));

    private static DateOnly? ParseDay(string? text) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var day) ? day : null;
}

public static class UserIdNames
{
    /// <summary>Prebid's SharedID: a first-party random id (cookie and local storage), no login.</summary>
    public const string SharedId = "sharedid";

    /// <summary>ID5: a probabilistic id from ID5; the publisher has a partner number.</summary>
    public const string Id5 = "id5";

    /// <summary>UID2 (The Trade Desk): an opaque token made from a reader's hashed email; needs the reader sign-up (H4).</summary>
    public const string Uid2 = "uid2";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { SharedId, Id5, Uid2 };

    /// <summary>The parameters each provider needs, by name.</summary>
    public static IReadOnlyList<string> RequiredParams(string name) => name switch
    {
        Id5 => ["partner"],
        Uid2 => ["serverPublicKey", "subscriptionId"],
        _ => []
    };
}

/// <summary>
/// A user ID provider. It runs only after the viewer's TCF consent (storage, and the provider's vendor); without consent
/// MudTail's Prebid does not load or call it. <see cref="Params"/> are public (they are in the page config).
/// </summary>
public sealed record UserIdProvider
{
    public const int MaxParamLength = 200;

    public string Name { get; init; } = "";
    public bool Enabled { get; init; }
    public IReadOnlyDictionary<string, string> Params { get; init; } = new Dictionary<string, string>();

    public IEnumerable<string> Validate()
    {
        if (!UserIdNames.All.Contains(Name)) { yield return $"User ID '{Name}': known ones are sharedid, id5 and uid2."; yield break; }
        var required = UserIdNames.RequiredParams(Name);
        foreach (var (key, value) in Params)
        {
            if (!required.Contains(key)) yield return $"User ID '{Name}': unknown parameter '{key}'.";
            else if (!Patterns.UserIdParam().IsMatch(value)) yield return $"User ID '{Name}': '{key}' has characters that are not allowed (letters, digits and + / = _ - . :, at most {MaxParamLength}).";
        }
        if (Enabled)
            foreach (var key in required.Where(k => !Params.TryGetValue(k, out var v) || string.IsNullOrWhiteSpace(v)))
                yield return $"User ID '{Name}': enabled needs '{key}'.";
    }
}
