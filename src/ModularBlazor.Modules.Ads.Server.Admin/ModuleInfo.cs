using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.Shell;

// The admin pages of the Ads Server: settings, slot types, section rules, country tiers and floors, posts without ads,
// and the GAM floor sync. Open to every signed-in user: the API decides (ads.settings, ads.posts in the user's tenant)
// and the pages show its answer.
[assembly: ClientModule(Name = "Ads", Layout = "default", RoutePrefixes = new[] { "ads" },
    Dependencies = new[] { "ModularBlazor.Modules.Ads.Server.Client" }, Styles = new[] { "ads.css" })]

// One entry in the main menu (a Lucide icon); the pages link to each other with a tab bar. i18n/ar.json translates it.
[assembly: MenuLink("ads", "Ads", "ads", Icon = "megaphone", Order = 50)]
