using CrestApps.OrchardCore;
using CrestApps.OrchardCore.BusinessHours;
using CrestApps.OrchardCore.ResourcePlanning;
using CrestApps.OrchardCore.Resources;
using CrestApps.OrchardCore.Staff;
using CrestApps.OrchardCore.Workforce;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Resource Planning",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = ResourcePlanningConstants.Features.ResourcePlanning,
    Name = "Resource Planning",
    Description = "Demand against capacity: scheduled work from project tasks, tickets and visits, each person's capacity from their contract or shifts minus time off, holidays and absences, soft and hard allocations with an over-capacity check, and a people-by-time heat map under Workforce.",
    Category = "Workforce",
    Dependencies =
    [
        StaffConstants.Features.Staff,
        WorkforceConstants.Features.Workforce,

        // The holidays people keep are the closed dates of a Business Hours schedule.
        BusinessHoursConstants.Features.BusinessHours,
        ResourcesConstants.Feature.Area,
    ]
)]
