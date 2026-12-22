namespace CrestApps.OrchardCore.Transactions.Models;

/// <summary>
/// Reads the state of a <see cref="PaymentAttempt"/>.
/// </summary>
public static class PaymentAttemptExtensions
{
    /// <summary>
    /// Gets whether the attempt has no final outcome yet.
    /// </summary>
    /// <param name="attempt">The payment attempt.</param>
    public static bool IsOpen(this PaymentAttempt attempt)
    {
        ArgumentNullException.ThrowIfNull(attempt);

        return !attempt.IsSuperseded && attempt.State is PaymentAttemptState.Created or PaymentAttemptState.Pending;
    }

    /// <summary>
    /// Gets whether the attempt has no final outcome yet and may take money without anyone doing anything more: the server
    /// made the charge, the provider is settling it, or the provider never answered. Nothing else may be charged for the
    /// same debt while it is in flight. A payment the payer has only opened in their browser is not in flight.
    /// </summary>
    /// <param name="attempt">The payment attempt.</param>
    public static bool IsInFlight(this PaymentAttempt attempt)
        => attempt.IsOpen() && (attempt.IsOffSession || attempt.IsUnanswered || attempt.SettlingUtc.HasValue);
}
