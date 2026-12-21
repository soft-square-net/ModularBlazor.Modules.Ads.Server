namespace ModularBlazor.Modules.Ads.Server.Core.Campaigns;

/// <summary>
/// The addresses a creative may carry. They end up in a public page (an <c>img src</c>, a link), so only <c>https</c>
/// is taken, and for images also the platform's own public storage address.
/// </summary>
public static class AdAddresses
{
    public const int MaxLength = 2000;

    /// <summary>The platform's address of a file in a public folder: <c>/api/storage/public/{tenant}/{fileId}/{name}</c>.</summary>
    public const string PublicStoragePrefix = "/api/storage/public/";

    /// <summary>An absolute <c>https</c> address with a host and without a user name or password in it.</summary>
    public static bool IsHttps(string? address) =>
        IsClean(address)
        && address!.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
        && Uri.TryCreate(address, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps && uri.Host.Length > 0 && uri.UserInfo.Length == 0;

    public static bool IsImage(string? address) => IsHttps(address) || IsPublicStorage(address);

    public static bool IsPublicStorage(string? address)
    {
        if (!IsClean(address) || !address!.StartsWith(PublicStoragePrefix, StringComparison.Ordinal)) return false;
        if (address.Contains('?') || address.Contains('#')) return false;
        var parts = address[PublicStoragePrefix.Length..].Split('/');
        // Exactly tenant, file id and name; none may climb or hide a slash once decoded.
        return parts.Length == 3 && parts.All(part =>
        {
            var text = Uri.UnescapeDataString(part);
            return text.Length > 0 && text is not ("." or "..") && !text.Contains('/') && !text.Contains('\\');
        });
    }

    // No spaces, control characters or backslashes: browsers rewrite them, so the address checked is not the one used.
    private static bool IsClean(string? address) =>
        address is { Length: > 0 and <= MaxLength } && !address.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c == '\\');
}
