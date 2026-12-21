using Microsoft.Extensions.Options;
using ModularBlazor.Modules.Ads.Server.UseCases;
using ModularBlazor.Modules.Ads.Server.UseCases.House;

namespace ModularBlazor.Modules.Ads.Server.Infrastructure.House;

/// <summary>
/// Fetches a creative's picture from Storage's public address (<c>/api/storage/public/{tenant}/{fileId}/{name}</c>, which
/// answers a redirect to a short-lived link) through the gateway (<c>Ads:Media:ApiBaseUrl</c>), anonymously. Only what
/// the use case asks for is fetched: a path it checked is a public storage path, never an address the caller chose.
/// Only picture types are passed on, at most <see cref="MediaOptions.MaxBytes"/> of them.
/// </summary>
public sealed class GatewayStoredPictures(HttpClient http, IOptions<AdsOptions> options) : IStoredPictures
{
    /// <summary>Types a browser draws in an <c>img</c>; SVG is left out on purpose (it can carry script when opened).</summary>
    public static readonly IReadOnlySet<string> PictureTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "image/png", "image/jpeg", "image/gif", "image/webp", "image/avif"
    };

    public bool Available => options.Value.Media.Configured;

    public async Task<StoredPicture?> FetchAsync(string publicPath, CancellationToken ct)
    {
        var media = options.Value.Media;
        if (!media.Configured || !publicPath.StartsWith('/')) return null;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(media.TimeoutSeconds, 1, 60)));
            var address = new Uri(new Uri(media.ApiBaseUrl!.TrimEnd('/') + "/"), publicPath.TrimStart('/'));
            using var response = await http.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode) return null;
            var type = response.Content.Headers.ContentType?.MediaType;
            if (type is null || !PictureTypes.Contains(type)) return null;
            if (response.Content.Headers.ContentLength > media.MaxBytes) return null;

            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var buffer = new MemoryStream();
            var chunk = new byte[16 * 1024];
            int read;
            while ((read = await stream.ReadAsync(chunk, timeout.Token)) > 0)
            {
                if (buffer.Length + read > media.MaxBytes) return null;
                buffer.Write(chunk, 0, read);
            }
            return buffer.Length == 0 ? null : new StoredPicture(type.ToLowerInvariant(), buffer.ToArray());
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException && !ct.IsCancellationRequested)
        {
            return null;
        }
    }
}
