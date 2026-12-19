using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Resources;
using CrestApps.OrchardCore.Tickets;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Tickets Changes",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = TicketsCmdbConstants.Features.Changes,
    Name = "Tickets Changes",
    Description = "Change management on tickets: a Change ticket type with a change type (standard, normal, emergency), a risk scored from a questionnaire, plans and a planned window; CAB approval through Approvals policies chosen by type and risk; standard changes from templates; emergency changes approved after implementation; and a change calendar that warns about changes on the same configuration items.",
    Category = "Service Desk",
    Dependencies =
    [
        TicketsCmdbConstants.Features.Assets,
        ApprovalsConstants.Features.Approvals,
        ResourcesConstants.Feature.Area,
    ]
)]
