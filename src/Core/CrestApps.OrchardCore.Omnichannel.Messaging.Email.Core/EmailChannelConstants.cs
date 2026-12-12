namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email;

/// <summary>
/// The constants of the email messaging channel.
/// </summary>
public static class EmailChannelConstants
{
    /// <summary>
    /// The channel's name, the same value as <c>OmnichannelConstants.Channels.Email</c>. It is spelled out rather than read
    /// from that constant because code scanning takes any value read from a member named "Email" for an email address,
    /// and the channel's name is written to the logs on every send; a test keeps the two equal.
    /// </summary>
    public const string ChannelName = "Email";

    /// <summary>
    /// The stable technical name of the provider inbox handler that receives inbound email.
    /// </summary>
    public const string InboxHandlerName = "email-inbound";

    /// <summary>
    /// The purpose the address passwords and webhook secrets are protected under.
    /// </summary>
    public const string SecretProtectorPurpose = "CrestApps.Omnichannel.Messaging.Email.Secrets";

    /// <summary>
    /// The kind of the unsubscribe scope the channel's own unsubscribe link has, on the site's e-mail preferences page:
    /// it stops all email to the address.
    /// </summary>
    public const string UnsubscribeScopeKind = "AllEmail";

    /// <summary>
    /// The route of the inbound email webhook, relative to the tenant; <c>{provider}</c> names the payload format.
    /// </summary>
    public const string InboundWebhookRoute = "api/omnichannel/email/inbound/{provider}";

    /// <summary>
    /// The route of the delivery events webhook (bounces, complaints, blocks), relative to the tenant; <c>{provider}</c>
    /// names the payload format.
    /// </summary>
    public const string DeliveryEventsRoute = "api/omnichannel/email/events/{provider}";

    /// <summary>
    /// The route the Gmail push subscription (Google Cloud Pub/Sub) posts to, relative to the tenant. Every call carries
    /// the site's inbound webhook key.
    /// </summary>
    public const string GmailPushRoute = "api/omnichannel/email/gmail/push";

    /// <summary>
    /// The stable technical name of the provider inbox handler that processes delivery events.
    /// </summary>
    public const string DeliveryEventsInboxHandlerName = "email-delivery-events";

    /// <summary>
    /// The document collection the delivery log, the suppression list and the sending state are stored in.
    /// </summary>
    public const string DeliverabilityCollectionName = "EmailDelivery";

    /// <summary>
    /// The header a webhook call can carry its secret key in, instead of the <c>key</c> query value.
    /// </summary>
    public const string WebhookKeyHeaderName = "X-Webhook-Key";

    /// <summary>
    /// The largest inbound email body kept, in characters. Longer bodies are cut, so one enormous email cannot bloat the
    /// thread or the durable inbox.
    /// </summary>
    public const int MaxBodyLength = 50_000;

    /// <summary>
    /// The largest inbound email accepted, in bytes, attachments included.
    /// </summary>
    public const long MaxInboundEmailBytes = 30L * 1024 * 1024;

    /// <summary>
    /// The features the email channel's module adds to the Email Messaging Channel.
    /// </summary>
    public static class Features
    {
        /// <summary>
        /// OAuth 2.0 sign-in of an address's mailbox (Microsoft 365, Google), with XOAUTH2 for IMAP and SMTP.
        /// </summary>
        public const string OAuth = "CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth";

        /// <summary>
        /// Microsoft Graph change notifications and delta query as an inbound source.
        /// </summary>
        public const string MicrosoftGraph = "CrestApps.OrchardCore.Omnichannel.Messaging.Email.MicrosoftGraph";

        /// <summary>
        /// Gmail push (Pub/Sub) and history as an inbound source.
        /// </summary>
        public const string Gmail = "CrestApps.OrchardCore.Omnichannel.Messaging.Email.Gmail";
    }

    /// <summary>
    /// The technical names of the built-in sending transports.
    /// </summary>
    public static class Transports
    {
        /// <summary>
        /// Orchard Core's email service, with the tenant's default provider or a named one.
        /// </summary>
        public const string OrchardCore = "OrchardCore";

        /// <summary>
        /// The address's own SMTP server.
        /// </summary>
        public const string Smtp = "Smtp";
    }

    /// <summary>
    /// The provider names inbound email is recorded under in the durable inbox.
    /// </summary>
    public static class Providers
    {
        /// <summary>
        /// Mail read from the address's mailbox over IMAP.
        /// </summary>
        public const string Imap = "imap";

        /// <summary>
        /// SendGrid Inbound Parse.
        /// </summary>
        public const string SendGrid = "sendgrid";

        /// <summary>
        /// Mailgun Routes.
        /// </summary>
        public const string Mailgun = "mailgun";

        /// <summary>
        /// Postmark inbound processing.
        /// </summary>
        public const string Postmark = "postmark";

        /// <summary>
        /// Amazon SES receiving, delivered through Amazon SNS.
        /// </summary>
        public const string AmazonSes = "ses";

        /// <summary>
        /// A raw RFC 822 message posted by anything that can relay mail, such as Cloudflare Email Workers or a Lambda.
        /// </summary>
        public const string Mime = "mime";

        /// <summary>
        /// The channel's own JSON shape, for automation platforms such as Power Automate, Zapier or Make.
        /// </summary>
        public const string Json = "json";
    }
}
