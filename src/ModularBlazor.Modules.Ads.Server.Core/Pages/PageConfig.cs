using System.Text.RegularExpressions;
using ModularBlazor.Modules.Ads.Server.Core.Settings;

namespace ModularBlazor.Modules.Ads.Server.Core.Pages;

/// <summary>
/// What a public page needs to show ads (the contract with Module.Site and MudTail's ads plugin, README "Page
/// config"): the GAM network, the consent tool, the label, page targeting and the slots.
/// </summary>
public sealed record PageConfig(
    bool Enabled,
    GptConfig Gpt,
    CmpConfig Cmp,
    IReadOnlyDictionary<string, string> Label,
    IReadOnlyDictionary<string, string> Targeting,
    IReadOnlyList<SlotConfig> Slots);

public sealed record GptConfig(string NetworkCode, LazyLoad Lazy);

public sealed record CmpConfig(string Kind, string? PublisherId);

/// <summary>One slot on the page. <see cref="After"/>: in-article slots, after this many paragraphs.</summary>
public sealed record SlotConfig(
    string Id,
    string Type,
    string AdUnit,
    IReadOnlyList<SlotSizes> Sizes,
    Reserve Reserve,
    int? After = null,
    bool? Closable = null);

/// <summary>Sizes from a viewport width up, each <c>[width, height]</c>.</summary>
public sealed record SlotSizes(int MinWidth, IReadOnlyList<int[]> Sizes);

/// <summary>Why a page has no ads.</summary>
public enum NoAdsReason { Off, NotConfigured, SectionOff, PostOff, NoSlots }

/// <summary>Builds a page's config from the settings; pure, so the rules are unit tested.</summary>
public static partial class PageConfigBuilder
{
    /// <summary>The section key used in ad unit paths when the page has no section.</summary>
    public const string NoSection = "general";

    public static (PageConfig? Config, NoAdsReason? Reason) Build(AdsSettings settings, string? postPublicId, string? section,
        string? language, bool postOff)
    {
        if (!settings.Enabled) return (null, NoAdsReason.Off);
        if (settings.GamNetworkCode is not { Length: > 0 } network) return (null, NoAdsReason.NotConfigured);
        if (postOff) return (null, NoAdsReason.PostOff);
        var rule = settings.RuleFor(section);
        if (rule is null || rule.Off) return (null, NoAdsReason.SectionOff);

        var sectionKey = section is { Length: > 0 } s && SafeSegment().IsMatch(s) ? s : NoSection;
        var lang = language is { Length: >= 2 } l ? l[..2].ToLowerInvariant() : "ar";
        var slots = new List<SlotConfig>();
        foreach (var code in rule.Slots)
        {
            if (settings.Slots.FirstOrDefault(t => t.Code == code) is not { } type) continue;
            var unit = $"/{network}/{type.AdUnit.Replace("{section}", sectionKey, StringComparison.Ordinal)}";
            var sizes = type.Sizes.OrderBy(z => z.MinWidth)
                .Select(z => new SlotSizes(z.MinWidth, [.. z.Sizes.Select(a => new[] { a.Width, a.Height })])).ToList();
            switch (type.Kind)
            {
                case SlotKinds.InArticle:
                    for (var i = 1; i <= rule.InArticleMax; i++)
                        slots.Add(new SlotConfig($"{type.Code}-{i}", type.Kind, unit, sizes, type.Reserve, After: rule.InArticleEvery * i));
                    break;
                case SlotKinds.MobileAnchor:
                    slots.Add(new SlotConfig(type.Code, type.Kind, unit, sizes, type.Reserve, Closable: true));
                    break;
                default:
                    slots.Add(new SlotConfig(type.Code, type.Kind, unit, sizes, type.Reserve));
                    break;
            }
        }
        if (slots.Count == 0) return (null, NoAdsReason.NoSlots);

        var targeting = new Dictionary<string, string> { ["section"] = sectionKey, ["lang"] = lang };
        if (postPublicId is { Length: > 0 } post && SafeSegment().IsMatch(post)) targeting["post"] = post;
        var cmp = new CmpConfig(settings.Cmp, settings.Cmp == CmpKinds.Google ? settings.AdSensePublisherId : null);
        return (new PageConfig(true, new GptConfig(network, settings.Lazy), cmp, settings.Labels, targeting, slots), null);
    }

    [GeneratedRegex("^[A-Za-z0-9_.-]{1,64}$")]
    private static partial Regex SafeSegment();
}
