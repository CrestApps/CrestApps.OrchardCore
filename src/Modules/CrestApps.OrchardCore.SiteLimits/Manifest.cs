using CrestApps.OrchardCore;
using CrestApps.OrchardCore.SiteLimits;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Site Limits",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = SiteLimitsConstants.Feature,
    Name = "Site Limits",
    Description = "Keeps a site within the limits of its plan and shows what is used of them under Settings > Plan and usage. Without a plan there are no limits. A child tenant whose plan has limits always has this feature on.",
    Category = "Infrastructure"
)]
