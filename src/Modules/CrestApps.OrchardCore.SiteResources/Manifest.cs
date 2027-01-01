using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Resources;
using CrestApps.OrchardCore.SiteResources;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Site Resources",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = SiteResourcesConstants.Features.Core,
    Name = "Site Resources Core",
    Description = "Keeps stylesheets and scripts in the site, serves them minified from their own addresses, adds them to the pages that get them, and imports and exports them. It has no admin pages. Enabled automatically by the features that need it.",
    Category = "Theming",
    EnabledByDependencyOnly = true
)]

[assembly: Feature(
    Id = SiteResourcesConstants.Features.SiteResources,
    Name = "Site Resources",
    Description = "Admin pages under Design to add, change and remove the live site's stylesheets and scripts, for every page of the front end or the admin, or only for the pages whose templates ask for them by name.",
    Category = "Theming",
    Dependencies =
    [
        ResourcesConstants.Feature.Area,
        SiteResourcesConstants.Features.Core,
    ]
)]
