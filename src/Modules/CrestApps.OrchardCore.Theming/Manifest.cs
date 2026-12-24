using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Resources;
using CrestApps.OrchardCore.Theming;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Theming",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version,
    Description = "Color schemes, a logo and a site name that a site sets up for its front-end theme.",
    Category = "Theming"
)]

[assembly: Feature(
    Id = ThemingConstants.Features.Area,
    Name = "Theming",
    Description = "Color schemes with a light and a dark mode, a scheme picker for visitors, and an uploaded logo and the site name in the header of front-end themes that build on it, such as the CrestApps theme.",
    Category = "Theming",
    EnabledByDependencyOnly = true,
    Dependencies =
    [
        OrchardCoreFeatureIds.Media,
        OrchardCoreFeatureIds.RecipesCore,
        OrchardCoreFeatureIds.Themes,
        ResourcesConstants.Feature.Area,
    ]
)]
