using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ModularBlazor.Modules.Ads.Server.Infrastructure.Gam;

/// <summary>
/// An OAuth access token for a Google service account (the JWT bearer grant, RS256), kept until a minute before it
/// expires. The key is read from the host's configuration only; it and the tokens are never logged or returned.
/// </summary>
public sealed class GoogleServiceAccount
{
    public const string Scope = "https://www.googleapis.com/auth/admanager";

    private readonly Key? _key;
    private readonly TimeProvider _clock;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _token;
    private DateTimeOffset _expires;

    public GoogleServiceAccount(string? json, TimeProvider clock)
    {
        _clock = clock;
        if (string.IsNullOrWhiteSpace(json)) return;
        try { _key = JsonSerializer.Deserialize<Key>(json); }
        catch (JsonException) { _key = null; }
    }

    public bool Usable => _key is { ClientEmail.Length: > 0, PrivateKey.Length: > 0 };

    public async Task<string> TokenAsync(HttpClient http, CancellationToken ct)
    {
        if (!Usable) throw new UseCases.Gam.GamException("The GAM service account key in the host configuration is not a valid key file.");
        await _gate.WaitAsync(ct);
        try
        {
            var now = _clock.GetUtcNow();
            if (_token is not null && now < _expires) return _token;
            var assertion = Assertion(now);
            using var response = await http.PostAsync(_key!.TokenUri ?? "https://oauth2.googleapis.com/token", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer",
                ["assertion"] = assertion
            }), ct);
            if (!response.IsSuccessStatusCode)
                throw new UseCases.Gam.GamException($"Google refused the service account ({(int)response.StatusCode}). Check the key and that the account is added to the GAM network.");
            var token = await response.Content.ReadFromJsonAsync<TokenResponse>(ct)
                ?? throw new UseCases.Gam.GamException("Google sent no access token.");
            _token = token.AccessToken;
            _expires = now.AddSeconds(Math.Max(60, token.ExpiresIn) - 60);
            return _token;
        }
        finally { _gate.Release(); }
    }

    private string Assertion(DateTimeOffset now)
    {
        static string B64(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var header = B64(Encoding.UTF8.GetBytes("""{"alg":"RS256","typ":"JWT"}"""));
        var claims = B64(JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object>
        {
            ["iss"] = _key!.ClientEmail!,
            ["scope"] = Scope,
            ["aud"] = _key.TokenUri ?? "https://oauth2.googleapis.com/token",
            ["iat"] = now.ToUnixTimeSeconds(),
            ["exp"] = now.AddMinutes(55).ToUnixTimeSeconds()
        }));
        using var rsa = RSA.Create();
        rsa.ImportFromPem(_key.PrivateKey);
        var signature = rsa.SignData(Encoding.ASCII.GetBytes($"{header}.{claims}"), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return $"{header}.{claims}.{B64(signature)}";
    }

    private sealed record Key(
        [property: JsonPropertyName("client_email")] string? ClientEmail,
        [property: JsonPropertyName("private_key")] string? PrivateKey,
        [property: JsonPropertyName("token_uri")] string? TokenUri);

    private sealed record TokenResponse(
        [property: JsonPropertyName("access_token")] string AccessToken,
        [property: JsonPropertyName("expires_in")] int ExpiresIn);
}
