using soft.square.net.ModularBlazor.Abstractions.Lookups;

namespace ModularBlazor.Modules.Ads.Server.Admin;

/// <summary>A post as the person picked it: the public id the ads API stores, and the title the page shows.</summary>
public sealed record PickedPost(string PublicId, string Title);

/// <summary>
/// The posts of the Content module, read through its "content.posts" lookup (no reference to that module): the ads API
/// keeps a post's public id only, and no page shows an id.
/// </summary>
public static class PickedPosts
{
    public const string Lookup = "content.posts";

    private const string PublicIdColumn = "PublicId";

    public static string? PublicIdOf(LookupItem item) =>
        item.Extra?.FirstOrDefault(p => string.Equals(p.Key, PublicIdColumn, StringComparison.OrdinalIgnoreCase)).Value;

    /// <summary>
    /// The public id of a post picked in the lookup picker, which keeps only the key and the text of what was picked:
    /// the post is looked up again by its title and matched on the key.
    /// </summary>
    public static async Task<string?> PublicIdOfAsync(ILookupService lookups, LookupItem picked)
    {
        for (var skip = 0; ;)
        {
            var page = await lookups.SearchAsync(Lookup, new LookupQuery { Q = picked.Text, Skip = skip, Take = 100, IncludeTotal = true });
            if (page.Items.FirstOrDefault(i => i.Key == picked.Key) is { } found) return PublicIdOf(found);
            if (!page.HasMore || page.Items.Count == 0) return null;
            skip += page.Items.Count;
        }
    }

    /// <summary>The title of a post, or null when the lookup no longer lists it or cannot be read.</summary>
    public static async Task<string?> TitleOfAsync(ILookupService lookups, string publicId)
    {
        try
        {
            // With a total the query is posted, and the answer carries the columns, so the public id can be checked.
            var page = await lookups.SearchAsync(Lookup, new LookupQuery { Q = publicId, Fields = [PublicIdColumn], Take = 10, IncludeTotal = true });
            return page.Items.FirstOrDefault(i => string.Equals(PublicIdOf(i), publicId, StringComparison.OrdinalIgnoreCase))?.Text;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return null; // the page still works without the title
        }
    }
}
