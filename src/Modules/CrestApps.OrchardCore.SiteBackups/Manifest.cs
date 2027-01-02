using CrestApps.OrchardCore;
using CrestApps.OrchardCore.SiteBackups;
using CrestApps.OrchardCore.TenantHierarchy;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Site Backups",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = SiteBackupsConstants.Features.SiteBackups,
    Name = "Site Backups",
    Description = "Backs up each child tenant by itself: its database, its files and the keys of its secrets, encrypted, in a folder outside the server. Turn it on in the parent tenant, after the folder and the key are in the host's configuration.",
    Category = "Infrastructure",
    Dependencies =
    [
        TenantHierarchyConstants.Features.Parent,
    ]
)]
