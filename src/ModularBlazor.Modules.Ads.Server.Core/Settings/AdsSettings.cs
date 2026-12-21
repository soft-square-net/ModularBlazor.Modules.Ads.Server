using System.Text.RegularExpressions;

namespace ModularBlazor.Modules.Ads.Server.Core.Settings;

/// <summary>
/// A tenant's ads settings: one document, saved as a whole and versioned by <c>AdsPolicy</c> (every save keeps the
/// previous document, which is the change log). Plain data with its own validation; no persistence concerns.
/// </summary>
public sealed record AdsSettings
{
    /// <summary>Ads are served only when on (and a GAM network code is set).</summary>
    public bool Enabled { get; init; }

    /// <summary>The Google Ad Manager network code (digits), e.g. <c>1234567</c>.</summary>
    public string? GamNetworkCode { get; init; }

    /// <summary>The AdSense publisher id, <c>ca-pub-…</c> or <c>pub-…</c>; feeds ads.txt and Google's CMP.</summary>
    public string? AdSensePublisherId { get; init; }

    /// <summary>The consent tool: <c>google</c> (Privacy &amp; messaging) or <c>none</c> (the site loads its own).</summary>
    public string Cmp { get; init; } = CmpKinds.Google;

    /// <summary>The label above every ad, per language (two-letter code).</summary>
    public IReadOnlyDictionary<string, string> Labels { get; init; } =
        new Dictionary<string, string> { ["ar"] = "إعلان", ["en"] = "Advertisement" };

    /// <summary>The ad slot types the sites can show.</summary>
    public IReadOnlyList<SlotType> Slots { get; init; } = [];

    /// <summary>Which slots each section shows; <see cref="SectionRule.AnySection"/> is the default rule.</summary>
    public IReadOnlyList<SectionRule> Sections { get; init; } = [];

    /// <summary>Country tiers for pricing; a country belongs to at most one tier.</summary>
    public IReadOnlyList<CountryTier> Tiers { get; init; } = [];

    /// <summary>The tier of countries no tier lists (and of unknown or VPN traffic).</summary>
    public string DefaultTier { get; init; } = "row";

    /// <summary>Minimum CPMs in USD, per tier, format, size and device.</summary>
    public IReadOnlyList<FloorRule> Floors { get; init; } = [];

    /// <summary>Countries (ISO 3166-1 alpha-2) where a matching house campaign wins without an auction (used from G3).</summary>
    public IReadOnlyList<string> HouseAlwaysWinsCountries { get; init; } = [];

    /// <summary>Extra ads.txt lines (SSPs, Amazon), besides the Google line made from the AdSense publisher id.</summary>
    public IReadOnlyList<string> AdsTxtLines { get; init; } = [];

    /// <summary>GPT lazy loading margins, in viewport percent.</summary>
    public LazyLoad Lazy { get; init; } = new();

    /// <summary>Header bidding with Prebid.js and our Prebid Server (G2); off unless saved on.</summary>
    public PrebidSettings Prebid { get; init; } = new();

    /// <summary>Limits for slots that a post's design places itself (A2); a document without it gets the defaults.</summary>
    public PlacementPolicy Placement { get; init; } = new();

    /// <summary>Ad refresh (G3d); off unless saved on. A document stored before G3d has no such block and reads as off.</summary>
    public RefreshPolicy Refresh { get; init; } = new();

    /// <summary>Ads inside videos (G4); off unless saved on. A document stored before G4 has no such block and reads as off.</summary>
    public VideoSettings Video { get; init; } = new();

    public const int MaxSlots = 20;
    public const int MaxSections = 500;
    public const int MaxTiers = 50;
    public const int MaxFloors = 1000;
    public const int MaxAdsTxtLines = 500;

    /// <summary>Every rule this document breaks; empty when it is valid.</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (GamNetworkCode is { Length: > 0 } code && !Patterns.NetworkCode().IsMatch(code))
            errors.Add("The GAM network code is digits only.");
        if (Enabled && string.IsNullOrWhiteSpace(GamNetworkCode))
            errors.Add("Ads can be on only with a GAM network code.");
        if (AdSensePublisherId is { Length: > 0 } pub && !Patterns.Publisher().IsMatch(pub))
            errors.Add("The AdSense publisher id looks like ca-pub-1234567890123456.");
        if (!CmpKinds.All.Contains(Cmp)) errors.Add($"The consent tool is one of: {string.Join(", ", CmpKinds.All)}.");
        if (Cmp == CmpKinds.Google && Enabled && string.IsNullOrWhiteSpace(AdSensePublisherId))
            errors.Add("Google's consent tool needs the AdSense publisher id.");
        foreach (var (lang, text) in Labels)
            if (!Patterns.Language().IsMatch(lang) || string.IsNullOrWhiteSpace(text) || text.Length > 40)
                errors.Add($"Label '{lang}': a two-letter language and a text of at most 40 characters.");

        if (Slots.Count > MaxSlots) errors.Add($"At most {MaxSlots} slot types.");
        Duplicates(Slots.Select(s => s.Code), "slot type", errors);
        foreach (var slot in Slots) errors.AddRange(slot.Validate());

        if (Sections.Count > MaxSections) errors.Add($"At most {MaxSections} section rules.");
        Duplicates(Sections.Select(s => s.Section), "section rule", errors);
        var codes = Slots.Select(s => s.Code).ToHashSet(StringComparer.Ordinal);
        foreach (var rule in Sections) errors.AddRange(rule.Validate(codes));

        if (Tiers.Count > MaxTiers) errors.Add($"At most {MaxTiers} country tiers.");
        Duplicates(Tiers.Select(t => t.Code), "tier", errors);
        Duplicates(Tiers.SelectMany(t => t.Countries), "country in the tiers", errors);
        foreach (var tier in Tiers) errors.AddRange(tier.Validate());
        var tiers = Tiers.Select(t => t.Code).ToHashSet(StringComparer.Ordinal);
        if (!tiers.Contains(DefaultTier)) errors.Add($"The default tier '{DefaultTier}' is not one of the tiers.");

        if (Floors.Count > MaxFloors) errors.Add($"At most {MaxFloors} floors.");
        Duplicates(Floors.Select(f => $"{f.Tier}/{f.Format}/{f.Size}/{f.Device}"), "floor", errors);
        foreach (var floor in Floors) errors.AddRange(floor.Validate(tiers));

        foreach (var country in HouseAlwaysWinsCountries)
            if (!Patterns.Country().IsMatch(country)) errors.Add($"'{country}' is not a two-letter country code.");
        if (AdsTxtLines.Count > MaxAdsTxtLines) errors.Add($"At most {MaxAdsTxtLines} ads.txt lines.");
        foreach (var line in AdsTxtLines)
            if (!AdsTxt.IsValidLine(line)) errors.Add($"Not an ads.txt line: '{line}'.");
        errors.AddRange(Lazy.Validate());
        errors.AddRange(Prebid.Validate(codes));
        errors.AddRange(Placement.Validate());
        errors.AddRange(Refresh.Validate());
        errors.AddRange(Video.Validate(Slots));
        return errors;
    }

    /// <summary>The tier a country belongs to (or the default tier).</summary>
    public string TierOf(string? country) =>
        country is { Length: 2 } c && Tiers.FirstOrDefault(t => t.Countries.Contains(c.ToUpperInvariant())) is { } tier
            ? tier.Code
            : DefaultTier;

    /// <summary>The rule for a section: its own one, else the default rule, else none.</summary>
    public SectionRule? RuleFor(string? section) =>
        (section is { Length: > 0 } ? Sections.FirstOrDefault(r => r.Section == section) : null)
        ?? Sections.FirstOrDefault(r => r.Section == SectionRule.AnySection);

    private static void Duplicates(IEnumerable<string> values, string what, List<string> errors)
    {
        foreach (var value in values.GroupBy(v => v, StringComparer.Ordinal).Where(g => g.Count() > 1))
            errors.Add($"The {what} '{value.Key}' appears more than once.");
    }

    /// <summary>The slot types of a video: a break that stops it, and a banner over it.</summary>
    public static IReadOnlyList<SlotType> VideoSlots() =>
    [
        new SlotType
        {
            Code = "video", Kind = SlotKinds.Video, AdUnit = "{section}/video",
            Sizes = [new SizeSet(0, [new(640, 360), new(1280, 720), new(1920, 1080)])],
            Reserve = new Reserve(0, 0), Placeable = false
        },
        new SlotType
        {
            Code = "video-overlay", Kind = SlotKinds.VideoOverlay, AdUnit = "{section}/video-overlay",
            Sizes = [new SizeSet(0, [new(320, 50), new(468, 60), new(728, 90)])],
            Reserve = new Reserve(0, 0), Placeable = false
        }
    ];

    /// <summary>
    /// The starting settings: off, the three G1 slot types, the decided country tiers, and one low protective floor
    /// per tier while prices are measured (the "measure first" decision). The floor value is a placeholder to tune.
    /// </summary>
    public static AdsSettings Starter() => new()
    {
        Slots =
        [
            new SlotType
            {
                Code = "top-banner", Kind = SlotKinds.TopBanner, AdUnit = "{section}/top",
                Sizes = [new SizeSet(0, [new(320, 50), new(320, 100)]), new SizeSet(768, [new(728, 90), new(970, 90), new(970, 250)])],
                Reserve = new Reserve(100, 250)
            },
            new SlotType
            {
                Code = "in-article", Kind = SlotKinds.InArticle, AdUnit = "{section}/in-article",
                Sizes = [new SizeSet(0, [new(300, 250), new(336, 280)])],
                Reserve = new Reserve(280, 280)
            },
            new SlotType
            {
                Code = "mobile-anchor", Kind = SlotKinds.MobileAnchor, AdUnit = "{section}/anchor",
                Sizes = [new SizeSet(0, [new(320, 50)])],
                Reserve = new Reserve(50, 0)
            },
            new SlotType
            {
                Code = "rail", Kind = SlotKinds.Rail, AdUnit = "{section}/rail",
                Sizes = [new SizeSet(768, [new(300, 250), new(300, 600)])],
                Reserve = new Reserve(0, 600)
            },
            new SlotType
            {
                Code = "between", Kind = SlotKinds.Between, AdUnit = "{section}/between",
                Sizes = [new SizeSet(0, [new(300, 250), new(336, 280)])],
                Reserve = new Reserve(280, 280)
            },
            .. VideoSlots()
        ],
        Sections = [new SectionRule { Section = SectionRule.AnySection, Slots = ["top-banner", "in-article", "mobile-anchor"] }],
        Tiers =
        [
            new CountryTier { Code = "sa", Name = "Saudi Arabia", Countries = ["SA"], Currency = "SAR" },
            new CountryTier { Code = "kw", Name = "Kuwait", Countries = ["KW"], Currency = "KWD" },
            new CountryTier { Code = "ae", Name = "UAE", Countries = ["AE"], Currency = "AED" },
            new CountryTier { Code = "eg", Name = "Egypt", Countries = ["EG"], Currency = "EGP" },
            new CountryTier { Code = "us", Name = "USA", Countries = ["US"] },
            new CountryTier { Code = "gulf", Name = "Other Gulf", Countries = ["QA", "BH", "OM"] },
            new CountryTier
            {
                Code = "eu", Name = "Europe",
                Countries = ["GB", "DE", "FR", "IT", "ES", "NL", "BE", "SE", "NO", "DK", "FI", "IE", "AT", "CH", "PL", "PT"]
            },
            new CountryTier { Code = "row", Name = "Rest of world", Countries = [] }
        ],
        DefaultTier = "row",
        Floors =
        [
            .. new[] { "sa", "kw", "ae", "eg", "us", "gulf", "eu", "row" }
                .Select(t => new FloorRule { Tier = t, Format = FloorFormats.Display, CpmUsd = 0.05m })
        ],
        HouseAlwaysWinsCountries = ["EG"]
    };
}

public static class CmpKinds
{
    public const string Google = "google";
    public const string None = "none";
    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { Google, None };
}

public static class SlotKinds
{
    public const string TopBanner = "top-banner";
    public const string InArticle = "in-article";
    public const string MobileAnchor = "mobile-anchor";

    /// <summary>A desktop sticky rectangle (a side column). Placed by a design only; section rules never add it.</summary>
    public const string Rail = "rail";

    /// <summary>A rectangle between two blocks of a design. Placed by a design only; section rules never add it.</summary>
    public const string Between = "between";

    /// <summary>An ad break that stops a video (before, in or after it). In a video's ad plan only, never on the page.</summary>
    public const string Video = "video";

    /// <summary>A banner over a playing video. In a video's ad plan only, never on the page.</summary>
    public const string VideoOverlay = "video-overlay";

    public static readonly IReadOnlySet<string> All =
        new HashSet<string>(StringComparer.Ordinal) { TopBanner, InArticle, MobileAnchor, Rail, Between, Video, VideoOverlay };

    /// <summary>The kinds inside a video: no page slot, no design block, no banner auction.</summary>
    public static readonly IReadOnlySet<string> InVideo = new HashSet<string>(StringComparer.Ordinal) { Video, VideoOverlay };

    /// <summary>The kinds only a design can place (a section rule has no way to say where they go).</summary>
    public static readonly IReadOnlySet<string> PlacedOnly = new HashSet<string>(StringComparer.Ordinal) { Rail, Between };

    /// <summary>The kinds a page may have only once (one top banner, one sticky anchor, one sticky rail).</summary>
    public static readonly IReadOnlyDictionary<string, int> MaxPerPage = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        [TopBanner] = 1, [MobileAnchor] = 1, [Rail] = 1
    };
}

/// <summary>Limits for the slots a post's design places (A2). Saved with the settings, so a change is in the history.</summary>
public sealed record PlacementPolicy
{
    public const int Ceiling = 12; // the public page endpoint takes at most this many placed values

    /// <summary>At most this many placed slots are served on one page; more are dropped and reported.</summary>
    public int MaxPlacedPerPage { get; init; } = 6;

    public IEnumerable<string> Validate()
    {
        if (MaxPlacedPerPage is < 0 or > Ceiling) yield return $"Placed slots per page: 0–{Ceiling}.";
    }
}

/// <summary>
/// Ad refresh (G3d): load a new ad in the same slot after some time. Off by default; turn it on only after refresh is
/// declared to Google (Ad Manager / AdX), otherwise the account is at risk. Out-of-range values are rejected, never clamped.
/// </summary>
public sealed record RefreshPolicy
{
    public const int MinSeconds = 30, MaxSeconds = 300, MinMax = 1, MaxMax = 5;

    public bool Enabled { get; init; }

    /// <summary>Seconds between two loads of a slot (30–300).</summary>
    public int Seconds { get; init; } = 60;

    /// <summary>The most refreshes of one slot in one page view (1–5).</summary>
    public int Max { get; init; } = 3;

    public IEnumerable<string> Validate()
    {
        if (Seconds is < MinSeconds or > MaxSeconds) yield return $"Ad refresh: the time between loads is {MinSeconds}–{MaxSeconds} seconds.";
        if (Max is < MinMax or > MaxMax) yield return $"Ad refresh: the most refreshes per slot is {MinMax}–{MaxMax}.";
    }
}

/// <summary>An ad slot type: where it sits (kind), its GAM ad unit (relative to the network), and its sizes.</summary>
public sealed record SlotType
{
    public string Code { get; init; } = "";
    public string Kind { get; init; } = SlotKinds.TopBanner;

    /// <summary>The ad unit path under the network, e.g. <c>{section}/top</c>; <c>{section}</c> is the section's key.</summary>
    public string AdUnit { get; init; } = "";

    /// <summary>Sizes per breakpoint (minimum viewport width in px); the widest matching set applies.</summary>
    public IReadOnlyList<SizeSet> Sizes { get; init; } = [];

    /// <summary>Space reserved before the ad loads, in px, so the page does not shift.</summary>
    public Reserve Reserve { get; init; } = new(0, 0);

    /// <summary>
    /// A designer may place this slot type in a post's design (the Ad slots pane lists it). Settings saved before A2
    /// have no such field, so they read as placeable.
    /// </summary>
    public bool Placeable { get; init; } = true;

    /// <summary>This slot type may be refreshed (G3d, needs <see cref="AdsSettings.Refresh"/> on); off unless switched on.</summary>
    public bool Refreshable { get; init; }

    public IEnumerable<string> Validate()
    {
        if (!Patterns.Code().IsMatch(Code)) yield return $"Slot type code '{Code}': lower-case letters, digits and dashes.";
        if (!SlotKinds.All.Contains(Kind)) yield return $"Slot type '{Code}': kind is one of {string.Join(", ", SlotKinds.All)}.";
        if (!Patterns.AdUnit().IsMatch(AdUnit)) yield return $"Slot type '{Code}': the ad unit is a path like 'news/top' (letters, digits, - _ . / and {{section}}).";
        if (Sizes.Count == 0) yield return $"Slot type '{Code}' needs at least one size.";
        if (Sizes.Select(s => s.MinWidth).Distinct().Count() != Sizes.Count) yield return $"Slot type '{Code}': one size set per breakpoint.";
        foreach (var set in Sizes)
        {
            if (set.MinWidth is < 0 or > 4000) yield return $"Slot type '{Code}': a breakpoint is 0–4000 px.";
            if (set.Sizes.Count == 0) yield return $"Slot type '{Code}': a breakpoint needs sizes.";
            foreach (var size in set.Sizes)
                if (size.Width is < 1 or > 2000 || size.Height is < 1 or > 2000) yield return $"Slot type '{Code}': size {size} is out of range.";
        }
        if (Reserve.Mobile is < 0 or > 1000 || Reserve.Desktop is < 0 or > 1000) yield return $"Slot type '{Code}': reserved height is 0–1000 px.";
    }
}

public sealed record SizeSet(int MinWidth, IReadOnlyList<AdSize> Sizes);

public sealed record AdSize(int Width, int Height)
{
    public override string ToString() => $"{Width}x{Height}";
}

public sealed record Reserve(int Mobile, int Desktop);

/// <summary>Which slots a section shows, and how in-article slots are spread.</summary>
public sealed record SectionRule
{
    /// <summary>The rule for sections without their own rule.</summary>
    public const string AnySection = "*";

    /// <summary>The section's key (its taxonomy term id), or <see cref="AnySection"/>.</summary>
    public string Section { get; init; } = AnySection;

    /// <summary>A section without ads (for example obituaries).</summary>
    public bool Off { get; init; }

    /// <summary>The slot type codes shown in this section.</summary>
    public IReadOnlyList<string> Slots { get; init; } = [];

    /// <summary>An in-article slot after every this many paragraphs.</summary>
    public int InArticleEvery { get; init; } = 4;

    /// <summary>At most this many in-article slots per page.</summary>
    public int InArticleMax { get; init; } = 3;

    public IEnumerable<string> Validate(IReadOnlySet<string> slotCodes)
    {
        if (Section != AnySection && !Patterns.Section().IsMatch(Section)) yield return $"Section '{Section}': a term id or '*'.";
        foreach (var slot in Slots.Where(s => !slotCodes.Contains(s))) yield return $"Section '{Section}': unknown slot type '{slot}'.";
        if (InArticleEvery is < 1 or > 50) yield return $"Section '{Section}': in-article every 1–50 paragraphs.";
        if (InArticleMax is < 0 or > 10) yield return $"Section '{Section}': at most 0–10 in-article slots.";
    }
}

/// <summary>A pricing tier: a named group of countries.</summary>
public sealed record CountryTier
{
    public string Code { get; init; } = "";
    public string Name { get; init; } = "";
    public IReadOnlyList<string> Countries { get; init; } = [];

    /// <summary>The currency house campaigns are priced in here (floors stay in USD). Settings saved before G3 read as USD.</summary>
    public string Currency { get; init; } = "USD";

    public IEnumerable<string> Validate()
    {
        if (!Patterns.Currency().IsMatch(Currency ?? "")) yield return $"Tier '{Code}': the currency is three upper-case letters, like SAR.";
        if (!Patterns.Code().IsMatch(Code)) yield return $"Tier code '{Code}': lower-case letters, digits and dashes.";
        if (string.IsNullOrWhiteSpace(Name) || Name.Length > 80) yield return $"Tier '{Code}' needs a name of at most 80 characters.";
        foreach (var country in Countries.Where(c => !Patterns.Country().IsMatch(c)))
            yield return $"Tier '{Code}': '{country}' is not an upper-case two-letter country code.";
    }
}

public static class FloorFormats
{
    public const string Display = "display";
    public const string Video = "video";
    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { Display, Video };
}

public static class FloorDevices
{
    public const string Any = "any";
    public const string Mobile = "mobile";
    public const string Desktop = "desktop";
    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { Any, Mobile, Desktop };
}

/// <summary>A minimum CPM (USD, net) for a tier, a format, and optionally a size and a device.</summary>
public sealed record FloorRule
{
    public string Tier { get; init; } = "";
    public string Format { get; init; } = FloorFormats.Display;

    /// <summary><c>*</c> for every size, or <c>300x250</c>.</summary>
    public string Size { get; init; } = "*";

    public string Device { get; init; } = FloorDevices.Any;
    public decimal CpmUsd { get; init; }

    public const decimal MaxCpm = 1000m;

    public IEnumerable<string> Validate(IReadOnlySet<string> tiers)
    {
        var name = $"{Tier}/{Format}/{Size}/{Device}";
        if (!tiers.Contains(Tier)) yield return $"Floor {name}: unknown tier.";
        if (!FloorFormats.All.Contains(Format)) yield return $"Floor {name}: format is display or video.";
        if (Size != "*" && !Patterns.Size().IsMatch(Size)) yield return $"Floor {name}: size is '*' or like 300x250.";
        if (!FloorDevices.All.Contains(Device)) yield return $"Floor {name}: device is any, mobile or desktop.";
        if (CpmUsd is < 0 or > MaxCpm) yield return $"Floor {name}: the CPM is 0–{MaxCpm} USD.";
        if (decimal.Round(CpmUsd, 2) != CpmUsd) yield return $"Floor {name}: at most two decimals.";
    }
}

public sealed record LazyLoad
{
    public int FetchMarginPercent { get; init; } = 200;
    public int RenderMarginPercent { get; init; } = 100;

    public IEnumerable<string> Validate()
    {
        if (FetchMarginPercent is < 0 or > 1000 || RenderMarginPercent is < 0 or > 1000)
            yield return "Lazy loading margins are 0–1000 %.";
        if (RenderMarginPercent > FetchMarginPercent) yield return "The render margin is at most the fetch margin.";
    }
}

internal static partial class Patterns
{
    [GeneratedRegex("^[0-9]{1,20}$")] public static partial Regex NetworkCode();
    [GeneratedRegex("^(ca-)?pub-[0-9]{10,20}$")] public static partial Regex Publisher();
    [GeneratedRegex("^[a-z]{2}$")] public static partial Regex Language();
    [GeneratedRegex("^[A-Z]{2}$")] public static partial Regex Country();
    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,39}$")] public static partial Regex Code();
    [GeneratedRegex("^[A-Za-z0-9_.-]{1,64}$")] public static partial Regex Section();
    [GeneratedRegex(@"^(\{section\}|[A-Za-z0-9_.\-]+)(/(\{section\}|[A-Za-z0-9_.\-]+)){0,4}$")] public static partial Regex AdUnit();
    [GeneratedRegex("^[0-9]{1,4}x[0-9]{1,4}$")] public static partial Regex Size();
    [GeneratedRegex("^[A-Za-z0-9_-]{1,40}$")] public static partial Regex AccountId();
    [GeneratedRegex("^[A-Za-z][A-Za-z0-9-]{0,39}$")] public static partial Regex HeaderName();
    [GeneratedRegex("^[a-z0-9]{2,40}$")] public static partial Regex BidderCode();
    [GeneratedRegex("^[0-9]{1,4}$")] public static partial Regex IabCategory();
    [GeneratedRegex("^[A-Za-z0-9_.:-]{1,64}$")] public static partial Regex DealId();
    [GeneratedRegex("^[A-Za-z0-9+/=_.:-]{1,200}$")] public static partial Regex UserIdParam();
    [GeneratedRegex("^[A-Z]{3}$")] public static partial Regex Currency();
}
