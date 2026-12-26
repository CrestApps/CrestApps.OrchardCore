using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Resources;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Reports",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version,
    Description = "Provides a reusable reporting framework with a shared admin Reports area, extensible filters, and exports.",
    Category = "Reporting"
)]

[assembly: Feature(
    Id = ReportsConstants.Feature,
    Name = "Reports",
    Description = "Adds the admin Reports area, the extensible report filter with a from/to date range, the uniform report renderer, and CSV export. Other modules contribute reports to this area.",
    Category = "Reporting",
    Dependencies =
    [
        ResourcesConstants.Feature.Area,
        OrchardCoreFeatureIds.Users,
    ]
)]

[assembly: Feature(
    Id = ReportsConstants.SubscriptionsFeature,
    Name = "Report Subscriptions",
    Description = "Emails reports on a schedule: a report every day, week or month for the period before, such as the sales report every Monday, with its numbers and tables and the report as a file.",
    Category = "Reporting",
    Dependencies =
    [
        ReportsConstants.Feature,
        OrchardCoreFeatureIds.Email,
        OrchardCoreFeatureIds.Jobs,
    ]
)]

[assembly: Feature(
    Id = ReportsConstants.BuilderFeature,
    Name = "Report Builder",
    Description = "Lets people build their own reports with drag and drop: pick data sets from any data source, join them, add calculated fields, filters, charts, and pivot tables, save reusable views, pin reports to the admin menu, and share reports with people, roles, or links.",
    Category = "Reporting",
    Dependencies =
    [
        ReportsConstants.Feature,
        OrchardCoreFeatureIds.DataPipelinesCore,
        OrchardCoreFeatureIds.Jobs,
    ]
)]
