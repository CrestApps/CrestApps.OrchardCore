using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Resources;
using CrestApps.OrchardCore.SiteResources;
using CrestApps.OrchardCore.ThemeDesigner;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Theme Designer",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = ThemeDesignerConstants.Features.ThemeDesigner,
    Name = "Theme Designer",
    Description = "Keep several looks for the site, such as one for the holidays, and publish the one visitors see. Each profile holds templates, stylesheets and scripts, which you preview before anyone else sees them, publish together, and take back to an earlier version when needed. The AI Agent's theme design tools work on the same profiles.",
    Category = "Theming",
    Dependencies =
    [
        OrchardCoreFeatureIds.TemplatesCore,
        OrchardCoreFeatureIds.AdminTemplatesCore,
        OrchardCoreFeatureIds.TemplatesAssistedCore,
        ResourcesConstants.Feature.Area,
        SiteResourcesConstants.Features.Core,
    ]
)]

[assembly: Feature(
    Id = ThemeDesignerConstants.Features.Layers,
    Name = "Theme Designer Layers",
    Description = "Adds widgets to appearance profiles, so what shows in the zones of the layout is previewed, published and taken back with the rest of the profile, and a page for the site's layers, which say when widgets show and which every profile shares.",
    Category = "Theming",
    Dependencies =
    [
        ThemeDesignerConstants.Features.ThemeDesigner,
        OrchardCoreFeatureIds.LayersCore,
    ]
)]
