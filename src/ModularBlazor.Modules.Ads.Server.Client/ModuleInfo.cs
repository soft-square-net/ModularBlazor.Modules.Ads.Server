using soft.square.net.ModularBlazor.Abstractions;

// The Ads API client as a hidden client module (catalog id "ModularBlazor.Modules.Ads.Server.Client"): no pages, no menu
// entry; it is loaded when a module that lists it in Dependencies is, and those modules resolve its types from it.
[assembly: ClientModule(Name = "Ads API client", Hidden = true)]
