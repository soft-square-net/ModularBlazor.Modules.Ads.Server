using System.Text.RegularExpressions;

namespace ModularBlazor.Modules.Ads.Server.Core.Settings;

/// <summary>
/// Ads inside videos (G4): the playback policy and, per section, where the ad breaks are. Rules only place breaks; what
/// fills a break is decided when the plan is served. Off unless saved on; a document stored before G4 reads as off.
/// </summary>
public sealed record VideoSettings
{
    public bool Enabled { get; init; }

    /// <summary>Ask Google Ad Manager for breaks our own ads do not fill (the player does so only with the viewer's consent).</summary>
    public bool Google { get; init; } = true;

    public VideoPolicy Policy { get; init; } = new();

    /// <summary>How long a picture shown as a whole ad break stays, in seconds.</summary>
    public int ImageSeconds { get; init; } = 8;

    public IReadOnlyList<VideoRule> Rules { get; init; } = [];

    public const int MaxRules = 500;
    public const int MinImageSeconds = 3, MaxImageSeconds = 30;

    /// <summary>
    /// The rule for a video: among the section's own rules the one with the highest minimum length the video reaches, else
    /// the same among the rules for all sections. A video of unknown length (a live stream) only matches rules without a minimum.
    /// </summary>
    public VideoRule? RuleFor(string? section, double? seconds)
    {
        var length = seconds ?? 0;
        return (section is { Length: > 0 } ? Best(section) : null) ?? Best(SectionRule.AnySection);

        VideoRule? Best(string wanted) => Rules.Where(r => r.Section == wanted && r.MinSeconds <= length).MaxBy(r => r.MinSeconds);
    }

    public IEnumerable<string> Validate(IReadOnlyList<SlotType> slots)
    {
        if (ImageSeconds is < MinImageSeconds or > MaxImageSeconds) yield return $"Video ads: a picture stays {MinImageSeconds}–{MaxImageSeconds} seconds.";
        foreach (var error in Policy.Validate()) yield return error;
        if (!Policy.Skippable && ImageSeconds > Policy.MaxNonSkippable)
            yield return "Video ads: a picture stays longer than the longest ad that cannot be skipped, so it would never play.";
        if (Rules.Count > MaxRules) yield return $"At most {MaxRules} video rules.";
        foreach (var repeated in Rules.GroupBy(r => (r.Section, r.MinSeconds)).Where(g => g.Count() > 1))
            yield return $"Video rule '{repeated.Key.Section}': more than one rule for videos from {repeated.Key.MinSeconds} seconds.";
        var kinds = slots.GroupBy(s => s.Code, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Kind, StringComparer.Ordinal);
        foreach (var rule in Rules)
            foreach (var error in rule.Validate(kinds)) yield return error;
    }
}

/// <summary>How ads behave in the player; sent with every plan. All times are seconds.</summary>
public sealed record VideoPolicy
{
    /// <summary>Content between two breaks; a break that comes sooner is dropped.</summary>
    public int MinGap { get; init; } = 120;

    /// <summary>Our own ads can be skipped after <see cref="SkipAfter"/>. (A flag, because the stored document leaves out nulls.)</summary>
    public bool Skippable { get; init; } = true;

    public int SkipAfter { get; init; } = 5;

    /// <summary>The longest ad that may play without a skip button.</summary>
    public int MaxNonSkippable { get; init; } = 30;

    public IEnumerable<string> Validate()
    {
        if (MinGap is < 0 or > 3600) yield return "Video ads: the time between two breaks is 0–3600 seconds.";
        if (SkipAfter is < 0 or > 60) yield return "Video ads: the skip button comes after 0–60 seconds.";
        if (MaxNonSkippable is < 5 or > 60) yield return "Video ads: the longest ad without a skip button is 5–60 seconds.";
    }
}

/// <summary>The breaks of a section's videos of at least <see cref="MinSeconds"/>, or no ads in them.</summary>
public sealed record VideoRule
{
    /// <summary>The section's key (its taxonomy term id), or <see cref="SectionRule.AnySection"/>.</summary>
    public string Section { get; init; } = SectionRule.AnySection;

    /// <summary>For videos at least this long; 0 for all, live streams included.</summary>
    public int MinSeconds { get; init; }

    /// <summary>No ads in these videos.</summary>
    public bool Off { get; init; }

    public IReadOnlyList<VideoBreak> Breaks { get; init; } = [];

    public const int MaxBreaks = 20;
    public const int MaxMinSeconds = 86_400;

    public IEnumerable<string> Validate(IReadOnlyDictionary<string, string> kinds)
    {
        var name = $"Video rule '{Section}'";
        if (Section != SectionRule.AnySection && !Patterns.Section().IsMatch(Section)) yield return $"{name}: the section is a term id or '*'.";
        if (MinSeconds is < 0 or > MaxMinSeconds) yield return $"{name}: the shortest video is 0–{MaxMinSeconds} seconds.";
        if (!Off && Breaks.Count == 0) yield return $"{name}: add a break, or mark it as without ads.";
        if (Breaks.Count > MaxBreaks) yield return $"{name}: at most {MaxBreaks} breaks.";
        foreach (var place in Breaks.GroupBy(b => (b.At, b.Slot)).Where(g => g.Count() > 1))
            yield return $"{name}: two breaks at {place.Key.At} with the slot type '{place.Key.Slot}'.";
        foreach (var brk in Breaks)
            foreach (var error in brk.Validate(name, kinds)) yield return error;
    }
}

/// <summary>One ad break. Its slot type says what it is: <c>video</c> stops the video, <c>video-overlay</c> lies over it.</summary>
public sealed partial record VideoBreak
{
    public const string Start = "start";
    public const string End = "end";

    /// <summary><c>start</c>, <c>end</c>, a time (<c>1:30</c>, <c>1:05:00</c>) or a share of the video (<c>50%</c>).</summary>
    public string At { get; init; } = Start;

    /// <summary>The code of a slot type of kind <see cref="SlotKinds.Video"/> or <see cref="SlotKinds.VideoOverlay"/>.</summary>
    public string Slot { get; init; } = SlotKinds.Video;

    /// <summary>Overlays: how long it stays, in seconds.</summary>
    public int Seconds { get; init; } = 15;

    public const int MinSeconds = 5, MaxSeconds = 120;

    public IEnumerable<string> Validate(string rule, IReadOnlyDictionary<string, string> kinds)
    {
        if (!IsPlace(At)) yield return $"{rule}: a break is at start, end, a time like 1:30 or a share like 50% (not '{At}').";
        if (!kinds.TryGetValue(Slot, out var kind) || !SlotKinds.InVideo.Contains(kind))
        {
            yield return $"{rule}: '{Slot}' is not a video slot type.";
            yield break;
        }
        if (kind != SlotKinds.VideoOverlay) yield break;
        if (At is Start or End) yield return $"{rule}: an overlay needs a time inside the video, not {At}.";
        if (Seconds is < MinSeconds or > MaxSeconds) yield return $"{rule}: an overlay stays {MinSeconds}–{MaxSeconds} seconds.";
    }

    private static bool IsPlace(string? at) => at is Start or End || (at is not null && Place().IsMatch(at));

    // 1%–99%, or m:ss / h:mm:ss above zero: the start and the end have their own words.
    [GeneratedRegex(@"^(?:[1-9][0-9]?%|(?![0:]+$)(?:[0-9]{1,2}:)?[0-9]{1,2}:[0-5][0-9])$", RegexOptions.CultureInvariant)]
    private static partial Regex Place();
}
