using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Assets;
using CrestApps.OrchardCore.Tickets;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Tickets Assets",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = TicketsCmdbConstants.Features.Assets,
    Name = "Tickets Assets",
    Description = "Links tickets to the assets they affect: an Assets panel on the ticket page with each asset's warranty and recent tickets, and a Tickets card on the asset page. Assets of another account stay hidden from a ticket.",
    Category = "Service Desk",
    Dependencies =
    [
        TicketsConstants.Features.Tickets,
        AssetsConstants.Features.Assets,
    ]
)]
