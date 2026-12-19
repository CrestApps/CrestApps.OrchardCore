using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Omnichannel.Messaging;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Email;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Tickets E-mail",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = TicketsEmailConstants.Feature,
    Name = "Tickets E-mail",
    Description = "Turns e-mail into tickets: an e-mail address maps to a desk and a ticket type; a new thread opens a ticket for the sender, a reply joins its ticket by the signed reference or the thread headers (never the subject), a reply from an agent's address is an agent reply, a reply to a ticket closed past its reopen window opens a follow-up, copied addresses of the same account become participants, automatic mail is quarantined, and requester e-mails go out from the mailbox in the thread.",
    Category = "Service Desk",
    Dependencies =
    [
        TicketsConstants.Features.Tickets,
        MessagingConstants.Feature.Email,
    ]
)]
