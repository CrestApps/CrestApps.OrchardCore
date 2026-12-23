using System.Text.Json.Serialization;

namespace CrestApps.OrchardCore.Transactions.Models;

/// <summary>
/// A charge of the payer's saved payment method scheduled on a transaction by
/// <see cref="Services.ISavedPaymentMethodChargeService"/>, with the attempts made so far. It is removed once the charge
/// goes through, or once the retries run out and the owner is asked to pay themselves. While a charge is in flight (the
/// provider is settling it, or never answered) it stays, with <see cref="ProcessingSinceUtc"/> set, so a charge that
/// fails days later is retried on the same schedule.
/// </summary>
public sealed class TransactionAutoCharge
{
    /// <summary>
    /// Gets or sets the identifier of the saved payment method someone chose to charge. It stays the one charged whatever
    /// the payer's default becomes. <see langword="null"/> when the card is the one a checkout kept
    /// (<see cref="SourceSessionId"/>), or the payer's default (<see cref="ChargesDefaultPaymentMethod"/>).
    /// </summary>
    public string SavedPaymentMethodId { get; set; }

    /// <summary>
    /// Gets or sets the checkout whose kept card is charged when no <see cref="SavedPaymentMethodId"/> is set, such as
    /// the checkout that took an installment plan's first payment or a booking's deposit. A guest's card is reached this
    /// way, since it is not kept among any owner's saved cards.
    /// </summary>
    public string SourceSessionId { get; set; }

    /// <summary>
    /// Gets whether nobody chose a payment method, so the payer's default is charged: the one that is the default when the
    /// charge is made, not when it was scheduled.
    /// </summary>
    [JsonIgnore]
    public bool ChargesDefaultPaymentMethod
        => string.IsNullOrEmpty(SavedPaymentMethodId) && string.IsNullOrEmpty(SourceSessionId);

    /// <summary>
    /// Gets or sets how many days after each declined charge the card is charged again, one entry per retry, or
    /// <see langword="null"/> to follow the retry schedule of the reminder settings. An empty list makes no retry. The
    /// module that owns the debt sets its own schedule here, such as the installment plan settings' retry days.
    /// </summary>
    public int[] RetryDays { get; set; }

    /// <summary>
    /// Gets or sets when the next charge is made, in UTC. While a charge is in flight, it is when the charge is checked
    /// again; nothing new is charged then.
    /// </summary>
    public DateTime NextAttemptUtc { get; set; }

    /// <summary>
    /// Gets or sets how many charges were declined so far. A charge that could not be made at all (the provider could
    /// not be reached) does not count.
    /// </summary>
    public int Attempts { get; set; }

    /// <summary>
    /// Gets or sets when the last charge was made, in UTC.
    /// </summary>
    public DateTime? LastAttemptUtc { get; set; }

    /// <summary>
    /// Gets or sets why the last charge was not taken.
    /// </summary>
    public string LastFailure { get; set; }

    /// <summary>
    /// Gets or sets since when a charge has been in flight, in UTC: accepted and settling, or sent to a provider that
    /// never answered. <see langword="null"/> when none is.
    /// </summary>
    public DateTime? ProcessingSinceUtc { get; set; }

    /// <summary>
    /// Gets or sets the payment attempt that is in flight.
    /// </summary>
    public string ProcessingAttemptId { get; set; }

    /// <summary>
    /// Gets or sets since when the charge has been kept waiting by another payment of the same balance that is not in
    /// flight, in UTC, such as one the payer opened and didn't finish. <see langword="null"/> when nothing keeps it waiting.
    /// </summary>
    public DateTime? WaitingSinceUtc { get; set; }

    /// <summary>
    /// Gets or sets when a payment issue was recorded because the charge had been waiting too long, in UTC. From then on a
    /// person can close the payment that keeps it waiting.
    /// </summary>
    public DateTime? WaitingReportedUtc { get; set; }

    /// <summary>
    /// Gets or sets since when the charge has been waiting because its payment method is being checked again, in UTC, or
    /// <see langword="null"/> when it can be charged.
    /// </summary>
    public DateTime? SuspendedSinceUtc { get; set; }

    /// <summary>
    /// Gets or sets when a payment issue was recorded because the payment method had been checked for too long, in UTC.
    /// </summary>
    public DateTime? SuspensionReportedUtc { get; set; }

    /// <summary>
    /// Gets or sets since when another module has had the charge wait (<see cref="Services.ITransactionChargeHold"/>), in UTC.
    /// <see langword="null"/> when none does.
    /// </summary>
    public DateTime? HeldSinceUtc { get; set; }

    /// <summary>
    /// Gets or sets the day the charge was planned for, in UTC, when it is made earlier than that because the payer asked. A
    /// charge that isn't taken then goes back to that day, without using up one of its retries.
    /// </summary>
    public DateTime? PlannedUtc { get; set; }

    /// <summary>
    /// Gets the delay before the next charge after <paramref name="declinedSoFar"/> declined ones by
    /// <see cref="RetryDays"/>, or <see langword="null"/> when no retry is left. Only meaningful when
    /// <see cref="RetryDays"/> is set.
    /// </summary>
    /// <param name="declinedSoFar">How many charges were declined so far.</param>
    public TimeSpan? GetRetryDelay(int declinedSoFar)
    {
        var retries = RetryDays ?? [];

        if (declinedSoFar < 1 || declinedSoFar > retries.Length)
        {
            return null;
        }

        return TimeSpan.FromDays(Math.Max(1, retries[declinedSoFar - 1]));
    }
}
