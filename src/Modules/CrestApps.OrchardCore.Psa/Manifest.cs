using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.BusinessHours;
using CrestApps.OrchardCore.Psa;
using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.ServiceLevels;
using CrestApps.OrchardCore.Staff;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.TimeTracker;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "PSA",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = PsaConstants.Features.Psa,
    Name = "PSA",
    Description = "Professional services automation for a managed service provider, composed from the service desk, service levels, business hours, accounts, staff, Time Tracker and rates: PSA settings (Settings > PSA) and a Get Started checklist. Set up a site with the PSA recipe to get the defaults.",
    Category = "PSA",
    Dependencies =
    [
        AccountsConstants.Feature,
        AccountsConstants.TeamFeature,
        BusinessHoursConstants.Features.BusinessHours,
        RatesConstants.Features.Rates,
        ServiceLevelsConstants.Features.ServiceLevels,
        StaffConstants.Features.Staff,
        TicketsConstants.Features.Tickets,
        TimeTrackerConstants.Features.TimeTracker,
    ]
)]
