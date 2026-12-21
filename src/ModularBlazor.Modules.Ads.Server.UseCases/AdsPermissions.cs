namespace ModularBlazor.Modules.Ads.Server.UseCases;

/// <summary>The module's permissions (the manifest lists <see cref="All"/>); admins grant them per tenant.</summary>
public static class AdsPermissions
{
    /// <summary>The ads settings: GAM, AdSense, consent, slots, section rules, tiers, floors, ads.txt, and the GAM sync.</summary>
    public const string Settings = "ads.settings";

    /// <summary>The list of posts shown without ads.</summary>
    public const string Posts = "ads.posts";

    /// <summary>Ads reports (from G6).</summary>
    public const string Reports = "ads.reports";

    /// <summary>Place ad slots in post designs: the Ad slots pane and the Ad slot block (A2). Not implied by any other right.</summary>
    public const string Place = "ads.place";

    /// <summary>House advertisers, campaigns and creatives (G3).</summary>
    public const string Campaigns = "ads.campaigns";

    /// <summary>Approve or reject house creatives; only approved ones are shown. Apart from editing them.</summary>
    public const string Approve = "ads.approve";

    public static IReadOnlyList<PermissionDefinition> All { get; } =
    [
        new(Settings, "Change the ads settings (GAM, AdSense, consent, slots, sections, country tiers, floors, ads.txt) and sync floors to GAM."),
        new(Posts, "Turn ads off and on for single posts."),
        new(Reports, "Read ads reports."),
        new(Place, "Place ad slots in post designs: the Ad slots pane and the Ad slot block."),
        new(Campaigns, "Manage house advertisers, campaigns and creatives (new and changed creatives wait for approval)."),
        new(Approve, "Approve or reject house creatives before they are shown.")
    ];
}
