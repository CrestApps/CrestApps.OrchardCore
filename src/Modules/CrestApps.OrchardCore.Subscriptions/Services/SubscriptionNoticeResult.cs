namespace CrestApps.OrchardCore.Subscriptions.Services;

/// <summary>
/// What became of an e-mail to a subscriber.
/// </summary>
internal enum SubscriptionNoticeResult
{
    /// <summary>
    /// It was sent.
    /// </summary>
    Sent,

    /// <summary>
    /// The subscriber has no e-mail address.
    /// </summary>
    NoAddress,

    /// <summary>
    /// The site can't send e-mail.
    /// </summary>
    MailIsOff,

    /// <summary>
    /// The e-mail could not be sent.
    /// </summary>
    Failed,
}
