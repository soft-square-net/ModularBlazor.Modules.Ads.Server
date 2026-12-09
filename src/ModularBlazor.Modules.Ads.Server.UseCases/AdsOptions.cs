namespace ModularBlazor.Modules.Ads.Server.UseCases;

/// <summary>Module settings (section <c>Ads</c>; defaults in the manifest, changed on the Host Modules page).</summary>
public sealed class AdsOptions
{
    /// <summary>The largest page a list or search returns.</summary>
    public int MaxPageSize { get; set; } = 100;
}
