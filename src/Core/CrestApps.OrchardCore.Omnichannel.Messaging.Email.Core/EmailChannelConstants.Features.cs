namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email;

static partial class EmailChannelConstants
{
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
}
