using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Geo;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Census Address Lookup",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = GeoConstants.Features.Census,
    Name = "Census Address Lookup",
    Description = "Finds the county, municipality and school district of an address in the United States. Each address looked up is sent to the U.S. Census Bureau's geocoder. No key is needed.",
    Category = "Geo"
)]
