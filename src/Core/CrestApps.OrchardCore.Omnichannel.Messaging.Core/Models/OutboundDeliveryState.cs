using System.Collections.Immutable;
using System.Globalization;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;

/// <summary>
/// The retry state of one outbound message, carried on the message itself so the bubble an agent sees and the
/// record the outbox retries from are the same thing. A provider that is briefly unreachable no longer costs the
/// agent their message: it is queued, retried on a widening schedule, and only marked failed once the schedule
/// is exhausted.
/// </summary>
public sealed class OutboundDeliveryState
{
    /// <summary>
    /// The backoff schedule, in minutes, applied after each failed attempt.
    /// </summary>
    public static readonly ImmutableArray<int> RetryDelayMinutes = [1, 5, 15, 60];

    /// <summary>
    /// Gets or sets how many times the provider has been asked to accept this message.
    /// </summary>
    public int Attempts { get; set; }

    /// <summary>
    /// Gets or sets the UTC time the next attempt is due, or <see langword="null"/> when no further attempt is
    /// scheduled (the message was accepted, or the schedule is exhausted).
    /// </summary>
    public DateTime? NextAttemptUtc { get; set; }

    /// <summary>
    /// Gets or sets the error the last attempt reported.
    /// </summary>
    public string LastError { get; set; }

    /// <summary>
    /// Gets or sets why the message was sent, so a retry presents it to the channel the way the first attempt did.
    /// </summary>
    public MessagingOutboundPurpose Purpose { get; set; }

    /// <summary>
    /// Gets or sets what the message is for, one of the consent purposes, when its sender said so. A retry is judged by
    /// the same purpose.
    /// </summary>
    public string ContactPurpose { get; set; }

    /// <summary>
    /// Gets or sets who said what the message is for.
    /// </summary>
    public string ContactPurposeSetBy { get; set; }

    /// <summary>
    /// Gets or sets the campaign the message was sent for.
    /// </summary>
    public string CampaignId { get; set; }

    /// <summary>
    /// Gets or sets the ready-made HTML body the message was sent with, when it had one, so a retry sends the same HTML
    /// rather than one built from the message's text. It is kept only until the message is sent or fails for good (see
    /// <see cref="Settle"/>).
    /// </summary>
    public string HtmlBody { get; set; }

    /// <summary>
    /// Gets or sets the unsubscribe link the message carried itself, when it carried its own, so a retry keeps it. It is
    /// kept only until the message is sent or fails for good (see <see cref="Settle"/>).
    /// </summary>
    public string UnsubscribeUrl { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the next attempt waits for the channel's turn (the address's sending
    /// limits or a pause) rather than for a retry after a failure. Only a held message is brought forward when the
    /// address's limits change.
    /// </summary>
    public bool IsHeld { get; set; }

    /// <summary>
    /// Gets the maximum number of attempts, which is the first attempt plus one per scheduled delay.
    /// </summary>
    public static int MaxAttempts => RetryDelayMinutes.Length + 1;

    /// <summary>
    /// Determines whether another attempt is allowed after the number of attempts already made.
    /// </summary>
    /// <param name="attempts">The number of attempts already made.</param>
    /// <returns><see langword="true"/> when the schedule has an attempt left.</returns>
    public static bool CanRetry(int attempts) => attempts < MaxAttempts;

    /// <summary>
    /// Determines whether another attempt is allowed after a refusal, given why the provider refused.
    /// </summary>
    /// <param name="attempts">The number of attempts already made.</param>
    /// <param name="errorCode">The provider-neutral refusal reason, when the provider gave one.</param>
    /// <returns><see langword="true"/> when the schedule has an attempt left and a retry could succeed.</returns>
    public static bool CanRetry(int attempts, string errorCode)
        => CanRetry(attempts) &&
            !string.Equals(errorCode, OmnichannelConstants.SmsErrorCodes.RecipientOptedOut, StringComparison.Ordinal) &&
            !string.Equals(errorCode, OmnichannelConstants.SmsErrorCodes.MediaNotSupported, StringComparison.Ordinal) &&
            !string.Equals(errorCode, OmnichannelConstants.MessagingErrorCodes.NotPermitted, StringComparison.Ordinal) &&
            !string.Equals(errorCode, OmnichannelConstants.MessagingErrorCodes.RecipientRejected, StringComparison.Ordinal);

    /// <summary>
    /// Returns the key of the next attempt to send a message. The same attempt has the same key after a restart, so a
    /// message that may have left is not sent twice.
    /// </summary>
    /// <param name="messageId">The message.</param>
    /// <param name="attempts">How many times the provider was asked already.</param>
    public static string GetAttemptKey(string messageId, int attempts)
        => string.Create(CultureInfo.InvariantCulture, $"message:{messageId}:{attempts}");

    /// <summary>
    /// Gets the delay before the attempt that follows the given number of attempts.
    /// </summary>
    /// <param name="attempts">The number of attempts already made.</param>
    /// <returns>The delay before the next attempt.</returns>
    public static TimeSpan GetDelay(int attempts)
    {
        var index = Math.Clamp(attempts - 1, 0, RetryDelayMinutes.Length - 1);

        return TimeSpan.FromMinutes(RetryDelayMinutes[index]);
    }

    /// <summary>
    /// Settles the message once it is sent or has failed for good: no attempt is due any more, and what only a retry
    /// needs is forgotten. A newsletter's HTML, kept on every recipient's message, would otherwise stay in the database,
    /// with each person's working unsubscribe link. The conversation keeps the message's text.
    /// </summary>
    public void Settle()
    {
        NextAttemptUtc = null;
        HtmlBody = null;
        UnsubscribeUrl = null;
    }
}
