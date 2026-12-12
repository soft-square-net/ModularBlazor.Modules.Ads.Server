using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Localization;
using ModularBlazor.Modules.Ads.Server.Designer.Blocks;
using ModularBlazor.Modules.Ads.Server.Designer.Contracts;
using soft.square.net.ModularBlazor.Abstractions.Shell;
using soft.square.net.Share.All.Localization;

namespace ModularBlazor.Modules.Ads.Server.Designer.Tests;

/// <summary>What every component test registers: the package's texts through the platform's own localizer, a fake Ads API and a studio registry.</summary>
public abstract class DesignerTestContext : BunitContext
{
    protected FakeAdsApi Api { get; } = new();
    protected StudioHandleRegistry Studios { get; } = new();
    protected FakeStudio Studio { get; } = new();
    protected StudioProblemSourceRegistry ProblemSources { get; } = new();

    protected DesignerTestContext()
    {
        Services.AddSingleton<IStringLocalizerFactory>(new EmbeddedJsonStringLocalizerFactory());
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(Api) { BaseAddress = new Uri("http://localhost/") });
        Services.AddSingleton(factory);
        Services.AddSingleton<IStudioHandles>(Studios);
        Services.AddSingleton<IStudioProblemSources>(ProblemSources);
        Studios.Register(Studio);
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    protected static ContributionContext Post => new("ads:adslots", AdDesignerKeys.PostContext, "42");

    protected static void InCulture(string culture, Action test)
    {
        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(culture);
            test();
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }
}

/// <summary>The Ads Server's slot-types endpoint, answered from memory; the calls are recorded.</summary>
public sealed class FakeAdsApi : HttpMessageHandler
{
    public List<string> Calls { get; } = [];
    public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

    public const string SlotTypes = """
        { "slotTypes": [
            { "code": "top-banner", "kind": "top-banner", "adUnit": "{section}/top", "placeable": true, "reserve": { "mobile": 100, "desktop": 250 },
              "sizes": [ { "minWidth": 0, "sizes": [[320,50]] }, { "minWidth": 768, "sizes": [[728,90],[970,250]] } ], "ampSizes": [[320,50]] },
            { "code": "in-article", "kind": "in-article", "adUnit": "{section}/in", "placeable": true, "reserve": { "mobile": 280, "desktop": 280 },
              "sizes": [ { "minWidth": 0, "sizes": [[300,250]] } ] },
            { "code": "rail", "kind": "rail", "adUnit": "{section}/rail", "placeable": false, "reserve": { "mobile": 0, "desktop": 600 },
              "sizes": [ { "minWidth": 768, "sizes": [[300,600]] } ] },
            { "code": "mobile-anchor", "kind": "mobile-anchor", "adUnit": "{section}/anchor", "placeable": true, "reserve": { "mobile": 50, "desktop": 0 },
              "sizes": [ { "minWidth": 0, "sizes": [[320,50]] } ] } ],
          "policy": { "maxPerPage": 3, "kinds": { "top-banner": 1, "mobile-anchor": 1 } } }
        """;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Calls.Add($"{request.Method} {request.RequestUri!.PathAndQuery}");
        if (Status != HttpStatusCode.OK) return Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent("{}", Encoding.UTF8, "application/json") });
        return Task.FromResult(request.RequestUri.PathAndQuery == "/api/ads/placement/slot-types"
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(SlotTypes, Encoding.UTF8, "application/json") }
            : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}

/// <summary>
/// The studio session as the pane sees it: the platform's handle (it records the applied operations and can refuse) and
/// the design view that A2-4's real handle will implement.
/// </summary>
public sealed class FakeStudio : IStudioHandle, IStudioDesignView
{
    public List<StudioBlock> AdBlocks { get; } = [];
    public HashSet<string> Held { get; } = [AdDesignerKeys.PlacePermission, AdDesignerKeys.ViewsPermission];
    public List<(string View, IReadOnlyList<StudioLayoutOp> Ops, StudioLayoutOptions? Options)> Applied { get; } = [];
    public StudioLayoutResult? Refuse { get; set; }
    public int Forks { get; private set; }

    public string Studio => AdDesignerKeys.Studio;
    public string ContextKey => AdDesignerKeys.PostContext;
    public string ContextValue => "42";
    public string View { get; set; } = StudioViews.Mobile;
    public string Culture => "ar";
    public string? Selection => null;
    public long Revision => 7;
    public bool Linked { get; set; }
    public string? LinkedTo => Linked ? "mobile" : null;
    public IReadOnlyList<string> Regions { get; set; } = ["main", "aside"];
    public string? SelectedRegion { get; set; }
    public event Action? Changed;

    public bool HoldsPermission(string permission) => Held.Contains(permission);
    public IReadOnlyList<StudioBlock> Blocks(string template) => template == AdDesignerKeys.Template ? AdBlocks : [];
    public IReadOnlyList<StudioProblem> Problems(string? selection = null) => [];
    public bool Select(string? partId) => true;
    public Task CheckAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<bool> ForkAsync(CancellationToken cancellationToken = default)
    {
        Forks++;
        Linked = false;
        Changed?.Invoke();
        return Task.FromResult(true);
    }

    public Task<StudioLayoutResult> ApplyLayoutAsync(string view, IReadOnlyList<StudioLayoutOp> ops, StudioLayoutOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        if (Refuse is { } refusal) return Task.FromResult(refusal);
        Applied.Add((view, ops, options));
        return Task.FromResult(StudioLayoutResult.Done(Revision + 1));
    }

    public void Raise() => Changed?.Invoke();

    public static StudioBlock Block(string part, string region, int index, string slot, string kind, int? after = null, bool hidden = false) =>
        new(part, region, index, JsonSerializer.SerializeToElement(new Dictionary<string, object?>
        {
            ["slot"] = slot, ["kind"] = kind, ["after"] = after, ["reserve"] = new { mobile = 100, desktop = 250 },
        }.Where(p => p.Value is not null).ToDictionary(p => p.Key, p => p.Value)), hidden);
}
