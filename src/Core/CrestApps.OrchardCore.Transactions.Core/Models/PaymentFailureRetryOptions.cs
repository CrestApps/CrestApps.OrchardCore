using CrestApps.OrchardCore.Payments;

namespace CrestApps.OrchardCore.Transactions.Core.Models;

/// <summary>
/// When a charge of a saved payment method is tried again, by why it was refused. A kind that isn't listed, and a refusal
/// without a kind such as a declined card, follows the debt's own schedule, or the reminder settings' (after 1, 3 and 5
/// days by default).
/// </summary>
public sealed class PaymentFailureRetryOptions
{
    /// <summary>
    /// Gets the days after each refused charge the payment method is charged again, one entry per retry, by the kind of
    /// failure (<see cref="PaymentFailureKinds"/>, or a kind of a provider module). An empty list makes no retry.
    /// </summary>
    public IDictionary<string, int[]> RetryDays { get; } = new Dictionary<string, int[]>(StringComparer.Ordinal);

    /// <summary>
    /// Gets the delay before the next charge for a kind of failure that has a schedule of its own.
    /// </summary>
    /// <param name="failureKind">The kind of failure, or <see langword="null"/>.</param>
    /// <param name="refusedSoFar">How many charges were refused so far.</param>
    /// <param name="delay">The delay, or <see langword="null"/> when no retry is left.</param>
    /// <returns><see langword="false"/> when the kind has no schedule of its own.</returns>
    public bool TryGetDelay(string failureKind, int refusedSoFar, out TimeSpan? delay)
    {
        delay = null;

        if (string.IsNullOrEmpty(failureKind) || !RetryDays.TryGetValue(failureKind, out var days))
        {
            return false;
        }

        if (refusedSoFar >= 1 && refusedSoFar <= days.Length)
        {
            delay = TimeSpan.FromDays(Math.Max(1, days[refusedSoFar - 1]));
        }

        return true;
    }
}
