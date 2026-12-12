using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;
using ModularBlazor.Modules.Ads.Server.Client;
using ModularBlazor.Modules.Ads.Server.Designer.Blocks;
using soft.square.net.ModularBlazor.Abstractions;

namespace ModularBlazor.Modules.Ads.Server.Designer.Panels;

/// <summary>What the pane and the editor share: the texts, the Ads API client on the gateway and the slot types.</summary>
public abstract class DesignerComponentBase : ComponentBase
{
    [Inject] protected IHttpClientFactory HttpClients { get; set; } = default!;
    [Inject] protected IStringLocalizerFactory Texts { get; set; } = default!;

    private IStringLocalizer? _l;

    /// <summary>This package's texts: its embedded i18n/{culture}.json, found by the host's localizer. Keys are the English texts.</summary>
    protected IStringLocalizer L => _l ??= Texts.Create(typeof(DesignerComponentBase));

    protected AdsClient Api => new(HttpClients.CreateClient(HttpClientNames.WebApi));

    protected AdSlotTypes Types { get; private set; } = AdSlotTypes.Empty;

    /// <summary>Why the slot types could not be read (the pane then lists the blocks with no names to check against), or null.</summary>
    protected string? TypesError { get; private set; }

    protected bool TypesLoaded { get; private set; }

    protected async Task LoadTypesAsync()
    {
        try
        {
            Types = AdSlotTypes.From(await Api.ListPlacementSlotTypesAsync());
            TypesError = null;
        }
        catch (AdsApiException forbidden) when (forbidden.StatusCode == 403)
        {
            TypesError = L["Your account may not read the ad slot types (ads.place)."];
        }
        catch (Exception ex) when (ex is AdsApiException or HttpRequestException)
        {
            TypesError = L["The ad slot types could not be read. Try again later."];
        }
        TypesLoaded = true;
    }

    protected string KindName(string kind) => L[AdKinds.Name(kind)];
}
