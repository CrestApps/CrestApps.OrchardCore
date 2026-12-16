using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email;
using CrestApps.OrchardCore.Omnichannel.Messaging;
using CrestApps.OrchardCore.Webhooks;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Email Messaging Channel",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version,
    Description = "Sends and receives email in the Omnichannel Messaging workspace.",
    Category = "Contact Center"
)]

[assembly: Feature(
    Id = MessagingConstants.Feature.Email,
    Name = "Email Messaging Channel",
    Description = "Adds email as a channel of the Omnichannel Messaging workspace: email addresses as omnichannel addresses, each sending through Orchard Core's email service or its own SMTP server; inbound email from provider webhooks (SendGrid, Mailgun, Postmark, Amazon SES, raw MIME or JSON) or from the address's own mailbox over IMAP; email entry points that route each address's mail to a queue, an agent or an AI agent; threaded replies with subjects and attachments; bounce handling; loop protection against automatic replies; and one-click unsubscribe on bulk mail.",
    Category = "Contact Center",
    Dependencies =
    [
        MessagingConstants.Feature.Workspace,
        WebhooksConstants.Feature.ProviderInbox,
        ConsentConstants.Features.Consent,
        OrchardCoreFeatureIds.Email,
    ]
)]

[assembly: Feature(
    Id = EmailChannelConstants.Features.OAuth,
    Name = "Email Mailbox Sign-In (OAuth)",
    Description = "Signs an email address in to its Microsoft 365 or Google mailbox with OAuth 2.0 instead of a password: the app registration is a Data Connection, the refresh token is kept in Orchard Core Secrets, IMAP and SMTP sign in with XOAUTH2, and a sign-in that stops working turns the mailbox off and tells the administrators.",
    Category = "Contact Center",
    Dependencies =
    [
        MessagingConstants.Feature.Email,
        DataConnectorConstants.Features.Http,
        OrchardCoreFeatureIds.Secrets,
    ]
)]

[assembly: Feature(
    Id = EmailChannelConstants.Features.MicrosoftGraph,
    Name = "Email from Microsoft Graph",
    Description = "Receives the mail of a Microsoft 365 mailbox signed in with OAuth through Microsoft Graph: a change notification, its client state checked, asks for a delta query of the Inbox, and each new message goes through the inbound receiver; the cursor moves only once the mail is committed.",
    Category = "Contact Center",
    Dependencies =
    [
        EmailChannelConstants.Features.OAuth,
        OrchardCoreFeatureIds.RateLimits,
    ]
)]

[assembly: Feature(
    Id = EmailChannelConstants.Features.Gmail,
    Name = "Email from Gmail",
    Description = "Receives the mail of a Google mailbox signed in with OAuth through the Gmail API: the mailbox's watch publishes to a Pub/Sub topic whose push subscription posts to the site with its webhook key, which asks for a read of the mailbox's history; each new message goes through the inbound receiver, and the history id moves only once the mail is committed.",
    Category = "Contact Center",
    Dependencies =
    [
        EmailChannelConstants.Features.OAuth,
        OrchardCoreFeatureIds.RateLimits,
    ]
)]
