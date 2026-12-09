namespace ModularBlazor.Modules.Ads.Server.UseCases;

/// <summary>Module settings (section <c>Ads</c>; defaults in the manifest).</summary>
public sealed class AdsOptions
{
    /// <summary>The largest page a list returns.</summary>
    public int MaxPageSize { get; set; } = 100;

    /// <summary>Google Ad Manager API access. A host secret: set it in the host's configuration, never on the Modules page.</summary>
    public GamOptions Gam { get; set; } = new();

    /// <summary>How our Prebid Server reads its stored requests from this module.</summary>
    public PbsOptions Pbs { get; set; } = new();
}

public sealed class PbsOptions
{
    /// <summary>
    /// The token Prebid Server sends when it fetches stored requests (a host secret, <c>Modules:Settings:ads:Ads:Pbs:Token</c>).
    /// Empty: the stored-request endpoint is off (404).
    /// </summary>
    public string? Token { get; set; }
}

public sealed class GamOptions
{
    /// <summary>
    /// The service account key (the JSON file Google gives), from host configuration
    /// <c>Modules:Settings:ads:Ads:Gam:ServiceAccountJson</c> (instance only, never stored in the module catalog).
    /// Empty: the GAM sync is off and the admin page says so.
    /// </summary>
    public string? ServiceAccountJson { get; set; }

    /// <summary>The Ad Manager REST API address.</summary>
    public string BaseUrl { get; set; } = "https://admanager.googleapis.com/v1/";

    public bool Configured => !string.IsNullOrWhiteSpace(ServiceAccountJson);
}
