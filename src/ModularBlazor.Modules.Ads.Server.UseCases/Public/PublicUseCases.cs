using ModularBlazor.Modules.Ads.Server.Core.AdsOff;
using ModularBlazor.Modules.Ads.Server.Core.Pages;
using ModularBlazor.Modules.Ads.Server.Core.Settings;
using ModularBlazor.Modules.Ads.Server.UseCases.House;
using ModularBlazor.Modules.Ads.Server.UseCases.Settings;

namespace ModularBlazor.Modules.Ads.Server.UseCases.Public;

/// <summary>The ads of a public page (anonymous). Not found: no ads on this page (the detail says why).</summary>
/// <param name="Placed">The slots a design placed, each <c>code@place</c> with an optional <c>~after</c> (see <see cref="PlacedSlot"/>).</param>
/// <param name="Tags">The post's tags, sent to bidders as keywords.</param>
public sealed record GetPageConfigQuery(string? Post, string? Section, string? Language, IReadOnlyList<string>? Placed = null,
    IReadOnlyList<string>? Tags = null) : IQuery<Result<PageConfig>>;

/// <summary>The tenant's ads.txt (anonymous).</summary>
public sealed record GetAdsTxtQuery : IQuery<Result<string>>;

public sealed class PublicHandlers(AdsSettingsReader reader, IReadRepository<AdsOffPost> off, TimeProvider clock, HouseCatalog? house = null) :
    IQueryHandler<GetPageConfigQuery, Result<PageConfig>>,
    IQueryHandler<GetAdsTxtQuery, Result<string>>
{
    public const string NoAdsPrefix = "No ads: ";

    public async ValueTask<Result<PageConfig>> Handle(GetPageConfigQuery query, CancellationToken ct)
    {
        var (placed, error) = PlacedSlot.ParseAll(query.Placed);
        if (error is not null) return Result<PageConfig>.Invalid(new ValidationError(error));
        var settings = (await reader.CurrentAsync(ct)).Settings;
        var postOff = query.Post is { Length: > 0 } post && await off.AnyAsync(new AdsOffByPublicIdSpec(post.Trim()), ct);
        var now = clock.GetUtcNow();
        var (config, reason) = PageConfigBuilder.Build(settings, query.Post, query.Section, query.Language, postOff, placed, query.Tags,
            DateOnly.FromDateTime(now.UtcDateTime));
        if (config is null) return Result<PageConfig>.NotFound(NoAdsPrefix + Describe(reason!.Value));
        // Our own ads (G3b): offered to the page only while there is a creative that could be shown.
        return house is not null && await house.AnyAsync(ModularBlazor.Modules.Ads.Server.Core.House.HouseDecider.DayNumberOf(now), ct) ? config with { House = HouseConfig.Default } : config;
    }

    public async ValueTask<Result<string>> Handle(GetAdsTxtQuery query, CancellationToken ct) =>
        AdsTxt.Build((await reader.CurrentAsync(ct)).Settings);

    private static string Describe(NoAdsReason reason) => reason switch
    {
        NoAdsReason.Off => "ads are off for this site.",
        NoAdsReason.NotConfigured => "no GAM network is set.",
        NoAdsReason.SectionOff => "ads are off in this section.",
        NoAdsReason.PostOff => "ads are off for this post.",
        _ => "no slots in this section."
    };
}
