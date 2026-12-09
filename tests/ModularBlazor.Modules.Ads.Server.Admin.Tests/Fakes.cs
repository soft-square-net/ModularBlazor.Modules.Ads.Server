using System.Net;
using System.Text;
using Microsoft.Extensions.Localization;
using soft.square.net.ModularBlazor.Abstractions.MudTail;
using soft.square.net.ModularBlazor.Abstractions.Shell;
using soft.square.net.Share.All.Localization;

namespace ModularBlazor.Modules.Ads.Server.Admin.Tests;

/// <summary>What every component test registers: the module's texts through the platform's own localizer, a fake API.</summary>
public abstract class AdsTestContext : BunitContext
{
    protected FakeApi Api { get; } = new();

    protected AdsTestContext()
    {
        // The host's localizer: each assembly's embedded i18n/{culture}.json, keys are the English texts.
        Services.AddSingleton<IStringLocalizerFactory>(new EmbeddedJsonStringLocalizerFactory());
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(Api) { BaseAddress = new Uri("http://localhost/") });
        Services.AddSingleton(factory);
        Services.AddScoped<MudTailRuntime>();
        JSInterop.Mode = JSRuntimeMode.Loose;
        ComponentFactories.AddStub<PageHeader>();
    }

    /// <summary>Runs <paramref name="test"/> with the UI in <paramref name="culture"/>, as a user who chose that language.</summary>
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

/// <summary>The module's API: two notes, answered from memory; every call is recorded.</summary>
public sealed class FakeApi : HttpMessageHandler
{
    public List<(string Method, string Path)> Calls { get; } = [];

    private const string Notes = """
        { "items": [
            { "id": 2, "title": "اجتماع التحرير", "body": "الساعة العاشرة", "createdBy": "u1", "createdAt": "2026-12-01T09:00:00Z", "updatedAt": "2026-12-01T09:00:00Z", "version": 0 },
            { "id": 1, "title": "Welcome", "body": "The first note.", "createdBy": "u1", "createdAt": "2026-11-30T09:00:00Z", "updatedAt": "2026-11-30T09:00:00Z", "version": 3 }
          ], "page": 1, "pageSize": 20, "total": 2 }
        """;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.PathAndQuery;
        Calls.Add((request.Method.Method, path));
        var answer = path.StartsWith("/api/ads/notes?", StringComparison.Ordinal) || path.StartsWith("/api/ads/notes/search?", StringComparison.Ordinal)
            ? Json(Notes)
            : new HttpResponseMessage(HttpStatusCode.NotFound);
        return Task.FromResult(answer);
    }

    private static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json")
    };
}

/// <summary>An open studio session as the Content Designer registers it: what a pane reads, and the layouts it was asked for.</summary>
public sealed class FakeStudioHandle(string postId) : IStudioHandle
{
    public string Studio => "contentdesigner";
    public string ContextKey => "content.post";
    public string ContextValue => postId;
    public string View { get; set; } = StudioViews.Desktop;
    public string Culture { get; set; } = "ar";
    public string? Selection { get; private set; }
    public long Revision { get; private set; } = 7;
    public List<StudioProblem> AllProblems { get; } = [];
    public List<(string View, IReadOnlyList<StudioLayoutOp> Ops, StudioLayoutOptions? Options)> Layouts { get; } = [];

    /// <summary>Set: the studio refuses every layout with this reason.</summary>
    public string? Refuse { get; set; }

    public event Action? Changed;

    public IReadOnlyList<StudioProblem> Problems(string? selection = null) =>
        [.. AllProblems.Where(p => selection is null || p.PartId == selection)];

    public Task<StudioLayoutResult> ApplyLayoutAsync(string view, IReadOnlyList<StudioLayoutOp> ops, StudioLayoutOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        Layouts.Add((view, ops, options));
        if (Refuse is not null) return Task.FromResult(StudioLayoutResult.Refused(StudioLayoutRefusals.Forbidden, Refuse, Revision));
        Revision++;
        Changed?.Invoke();
        return Task.FromResult(StudioLayoutResult.Done(Revision));
    }

    public bool Select(string? partId)
    {
        Selection = partId;
        Changed?.Invoke();
        return true;
    }

    public Task CheckAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}
