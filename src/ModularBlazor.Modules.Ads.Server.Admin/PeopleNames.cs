using soft.square.net.ModularBlazor.Abstractions.Users;

namespace ModularBlazor.Modules.Ads.Server.Admin;

/// <summary>Names for the user ids the ads API stores ("saved by", "set by"), from the platform's name resolver.</summary>
public static class PeopleNames
{
    public static async Task<IReadOnlyDictionary<string, string>> OfAsync(IUserNameService names, IEnumerable<string?> userIds)
    {
        try
        {
            return await names.ResolveAsync(userIds) ?? new Dictionary<string, string>();
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return new Dictionary<string, string>(); // shown as "Unknown user"
        }
    }
}
