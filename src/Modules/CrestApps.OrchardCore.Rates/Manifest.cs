using CrestApps.OrchardCore;
using CrestApps.OrchardCore.ExchangeRates;
using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.Resources;
using CrestApps.OrchardCore.Staff;
using CrestApps.OrchardCore.TimeTracker;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Rates",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = RatesConstants.Features.Rates,
    Name = "Rates",
    Description = "What an hour of work is charged and what it costs: work roles, rate cards keyed by work role and Time Tracker stage for everyone, a customer, an agreement or a project, and the resolver that finds the rate of a piece of work on its date.",
    Category = "Organization",
    Dependencies =
    [
        ExchangeRatesConstants.Features.Area,
        ResourcesConstants.Feature.Area,
        StaffConstants.Features.Staff,
        TimeTrackerConstants.Features.TimeTracker,
    ]
)]

[assembly: Feature(
    Id = RatesConstants.Features.Api,
    Name = "Rates API",
    Description = "Lets other systems ask the rate of a piece of work over a JSON API, api/rates/v1, with the caller's rate permissions: the cost of the person's hour only for callers who may see costs. Enable OpenAPI to document it.",
    Category = "Organization",
    Dependencies =
    [
        RatesConstants.Features.Rates,
    ]
)]
