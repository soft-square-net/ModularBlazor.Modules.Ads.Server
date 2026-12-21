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

    /// <summary>Where the pictures of house ads are fetched from (Storage's public address, through the gateway).</summary>
    public MediaOptions Media { get; set; } = new();
}

public sealed class MediaOptions
{
    /// <summary>
    /// The gateway's address the module reaches Storage at, such as <c>https://api.example.com</c>
    /// (<c>Modules:Settings:ads:Ads:Media:ApiBaseUrl</c>). Empty: <c>/_ads/media/{id}</c> answers a redirect to the
    /// picture's storage address instead of streaming it.
    /// </summary>
    public string? ApiBaseUrl { get; set; }

    /// <summary>The largest picture streamed through, in bytes.</summary>
    public int MaxBytes { get; set; } = 5 * 1024 * 1024;

    /// <summary>How long to wait for Storage, in seconds.</summary>
    public int TimeoutSeconds { get; set; } = 10;

    public bool Configured => Uri.TryCreate(ApiBaseUrl, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https";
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
