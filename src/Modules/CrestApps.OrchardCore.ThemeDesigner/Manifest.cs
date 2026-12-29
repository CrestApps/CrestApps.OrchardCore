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
    Description = "Keep several looks for the site, such as one for the holidays, and publish the one visitors see. Each profile holds templates, stylesheets, scripts and widgets, which you preview before anyone else sees them, publish together, and take back to an earlier version when needed. The AI Agent's theme design tools work on the same profiles.",
    Category = "Theming",
    Dependencies =
    [
        OrchardCoreFeatureIds.TemplatesCore,
        OrchardCoreFeatureIds.AdminTemplatesCore,
        OrchardCoreFeatureIds.TemplatesAssistedCore,
        ResourcesConstants.Feature.Area,
        SiteResourcesConstants.Features.Core,
        OrchardCoreFeatureIds.Widgets,
        OrchardCoreFeatureIds.Rules,
    ]
)]
