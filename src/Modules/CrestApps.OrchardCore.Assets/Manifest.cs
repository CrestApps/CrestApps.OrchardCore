using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Addresses;
using CrestApps.OrchardCore.Assets;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Resources;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Assets",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = AssetsConstants.Features.Assets,
    Name = "Assets",
    Description = "Equipment, vehicles, tools and units installed at customers: types with attributes and meters, a hierarchy, warranty and meter readings.",
    Category = "Field Service",
    Dependencies =
    [
        ResourcesConstants.Feature.Area,
        AddressConstants.Feature.ModuleId,
    ]
)]

[assembly: Feature(
    Id = AssetsConstants.Features.Fleet,
    Name = "Fleet",
    Description = "Books vehicles, equipment and tools on their own Equipment calendars, so they can't be double-booked, and keeps the stock a van carries at its own Inventory location.",
    Category = "Field Service",
    Dependencies =
    [
        AssetsConstants.Features.Assets,
        CalendarsConstants.Features.Resources,
    ]
)]

[assembly: Feature(
    Id = AssetsConstants.Features.Relationships,
    Name = "Asset Relationships",
    Description = "Configuration items linked to each other (depends on, runs on, connected to, installed on, contains, backed up by), shown on the asset's page with what a failure would impact.",
    Category = "Field Service",
    Dependencies =
    [
        AssetsConstants.Features.Assets,
    ]
)]

[assembly: Feature(
    Id = AssetsConstants.Features.Software,
    Name = "Software Licenses",
    Description = "Software licenses with their seats, expiry, account and the assets they are installed on. With Follow-ups on, the people who manage assets are told before one expires.",
    Category = "Field Service",
    Dependencies =
    [
        AssetsConstants.Features.Assets,
    ]
)]

[assembly: Feature(
    Id = AssetsConstants.Features.Discovery,
    Name = "Asset Discovery",
    Description = "Keeps assets up to date from other systems, such as a remote monitoring tool: each discovered device is matched by its external key and updated, without overwriting the values people set by hand.",
    Category = "Field Service",
    Dependencies =
    [
        AssetsConstants.Features.Assets,
    ]
)]
