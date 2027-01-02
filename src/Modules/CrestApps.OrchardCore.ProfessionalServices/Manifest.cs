using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.BusinessHours;
using CrestApps.OrchardCore.ProfessionalServices;
using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.ServiceLevels;
using CrestApps.OrchardCore.Staff;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.TimeTracker;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Professional Services",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = ProfessionalServicesConstants.Features.ProfessionalServices,
    Name = "Professional Services",
    Description = "Professional services automation for a managed service provider, composed from the service desk, service levels, business hours, accounts, staff, Time Tracker and rates: Professional services settings (Settings > Professional services) and a Get Started checklist. Set up a site with the Professional Services recipe to get the defaults.",
    Category = "Professional Services",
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
