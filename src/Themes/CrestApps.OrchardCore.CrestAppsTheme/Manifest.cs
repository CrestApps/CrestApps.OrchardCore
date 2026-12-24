using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Theming;
using OrchardCore.DisplayManagement.Manifest;

[assembly: Theme(
    Name = "CrestApps Theme",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version,
    Description = "The default front-end theme of the CrestApps modules: TheTheme with color schemes you set up in the admin, light and dark modes, a scheme picker for visitors, and your own logo.",
    BaseTheme = "TheTheme",
    Dependencies = [ThemingConstants.Features.Area],
    Tags = ["Bootstrap", "Default", "Color schemes"]
)]
