using CrestApps.OrchardCore;
using CrestApps.OrchardCore.ProfessionalServices.Analytics;
using CrestApps.OrchardCore.Reports;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Professional Services Analytics",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = ProfessionalServicesAnalyticsConstants.Feature,
    Name = "Professional Services Analytics",
    Description = "Cross-module professional services KPIs, computed from the blocks' data sets: service, delivery and financial KPI reports and dashboard tiles, and a snapshot every night for the trends. Financial KPIs need View professional services financial KPIs.",
    Category = "Professional Services",
    Dependencies =
    [
        ReportsConstants.Feature,
        OrchardCoreFeatureIds.DataPipelinesCore,
    ]
)]
