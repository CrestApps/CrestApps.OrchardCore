using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Psa.Analytics;
using CrestApps.OrchardCore.Reports;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "PSA Analytics",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = PsaAnalyticsConstants.Feature,
    Name = "PSA Analytics",
    Description = "The PSA's cross-module KPIs, computed from the blocks' data sets: service, delivery and financial KPI reports and dashboard tiles, and a snapshot every night for the trends. Financial KPIs need View PSA financials.",
    Category = "PSA",
    Dependencies =
    [
        ReportsConstants.Feature,
        OrchardCoreFeatureIds.DataPipelinesCore,
    ]
)]
