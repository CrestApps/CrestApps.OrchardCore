using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Messaging;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.Webhooks;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "SMS Messaging Channel",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version,
    Description = "Sends and receives text messages in the Omnichannel Messaging workspace.",
    Category = "Contact Center"
)]

[assembly: Feature(
    Id = MessagingConstants.Feature.Sms,
    Name = "SMS Messaging Channel",
    Description = "Adds SMS as a channel of the Omnichannel Messaging workspace: SMS numbers as omnichannel addresses with a per-number provider, SMS inbound entry points that route each number's texts, the per-number provider dispatcher, two-way send and receive through every SMS provider that raises inbound messages, the carrier keywords (STOP, START, HELP), and a Send SMS button beside phone-number fields.",
    Category = "Contact Center",
    Dependencies =
    [
        MessagingConstants.Feature.Workspace,
        OutboundRulesConstants.FeatureId,
        WebhooksConstants.Feature.ProviderInbox,
        OrchardCoreFeatureIds.Sms,
    ]
)]
