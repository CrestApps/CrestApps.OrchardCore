using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Geo;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.LocalTaxes;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Local Tax Suggestions",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = LocalTaxesConstants.Feature,
    Name = "Local Tax Suggestions",
    Description = "Suggests the local tax codes of a pay profile's tax elections, such as an Ohio municipality or a Pennsylvania political subdivision, from the home and work address. A person confirms each code. The addresses looked up are sent to the U.S. Census Bureau's geocoder.",
    Category = "Payroll",
    Dependencies =
    [
        PayrollConstants.Features.UnitedStates,
        GeoConstants.Features.Census,
    ]
)]
