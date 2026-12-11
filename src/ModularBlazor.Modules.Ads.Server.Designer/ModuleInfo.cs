using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.Shell;
using ModularBlazor.Modules.Ads.Server.Designer;
using ModularBlazor.Modules.Ads.Server.Designer.Contracts;
using ModularBlazor.Modules.Ads.Server.Designer.Panels;

// The authoring side of Ads in the Content Designer studio. No pages and no menu entry: the studio mounts its pane and
// editor. The API client is the hidden client module the Admin pages use too.
[assembly: ClientModule(Name = "Ads designer", Layout = "default",
    Dependencies = new[] { "ModularBlazor.Modules.Ads.Server.Client" }, Styles = new[] { "designer.css" })]

// The "Ad slots" pane (title in i18n/ar.json): the ad blocks of the view being designed. It is shown to everyone who can
// open a post's design (contentdesigner.read) and edits only for ads.place; the permission list is "any one of".
[assembly: DockPanel("adslots", "Ad slots", typeof(AdSlotsPanel), ForStudio = AdDesignerKeys.Studio,
    ForContext = new[] { AdDesignerKeys.PostContext }, Area = "right", Icon = "megaphone", Order = 60,
    Permissions = new[] { AdDesignerKeys.PlacePermission, AdDesignerKeys.ReadPermission })]

// The toolbox entry and the Properties editor of the ad-slot block. The studio reads this when it lists block templates
// (see Contracts/StudioBlockContributionAttribute.cs: the contract A2-4 adopts).
[assembly: StudioBlockContribution(AdDesignerKeys.Template, "Ad slot", typeof(AdSlotEditor), Studio = AdDesignerKeys.Studio,
    Icon = "megaphone", Permissions = new[] { AdDesignerKeys.PlacePermission })]
