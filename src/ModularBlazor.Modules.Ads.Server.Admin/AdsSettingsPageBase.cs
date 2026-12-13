using Microsoft.AspNetCore.Components;
using ModularBlazor.Modules.Ads.Server.Client;
using soft.square.net.ModularBlazor.Abstractions.Users;

namespace ModularBlazor.Modules.Ads.Server.Admin;

/// <summary>
/// A page that edits part of the settings document: it loads the current version, the page changes
/// <see cref="Settings"/>, and <see cref="SaveAsync"/> saves the whole document as the next version, based on the version
/// it loaded (409 when someone saved since: reload).
/// </summary>
public abstract class AdsSettingsPageBase : AdsPageBase
{
    protected AdsSettingsDto? Current { get; private set; }
    protected AdsSettings? Settings => Current?.Settings;
    protected string? Comment { get; set; }

    [Inject] private IUserNameService Names { get; set; } = default!;

    private IReadOnlyDictionary<string, string> _savers = new Dictionary<string, string>();

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender) await ReloadAsync();
    }

    protected Task ReloadAsync() => RunAsync(async () =>
    {
        Current = await Api.GetSettingsAsync();
        _savers = await PeopleNames.OfAsync(Names, [Current.SavedBy]);
        Loaded();
    });

    /// <summary>Called after each load, to copy the settings into the page's form.</summary>
    protected virtual void Loaded() { }

    /// <summary>Called before a save, to copy the form back into <see cref="Settings"/>; return problems to stop.</summary>
    protected virtual IReadOnlyList<string> Apply() => [];

    protected async Task SaveAsync()
    {
        if (Current is null) return;
        var problems = Apply();
        if (problems.Count > 0)
        {
            Error = string.Join("\n", problems);
            return;
        }
        var basedOn = Current.Version;
        await RunAsync(async () =>
        {
            Current = await Api.SaveSettingsAsync(new SettingsSave { BasedOn = basedOn, Settings = Current.Settings, Comment = string.IsNullOrWhiteSpace(Comment) ? null : Comment.Trim() });
            Comment = null;
            _savers = await PeopleNames.OfAsync(Names, [Current.SavedBy]);
            Loaded();
            await MudTail.ToastAsync(L["Saved as version {0}.", Current.Version], "success");
        });
    }

    protected string VersionText => Current is null ? "" : Current.Starter
        ? L["Starter settings, not saved yet."]
        : L["Version {0}, saved by {1} on {2}.", Current.Version, SaverName(Current.SavedBy), When(Current.SavedAt)];

    private string SaverName(string? id) => id is not null && _savers.TryGetValue(id, out var name) ? name : L["Unknown user"];
}
