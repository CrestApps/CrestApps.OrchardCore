namespace CrestApps.OrchardCore.Bookings.Services;

/// <summary>
/// What charging a booking balance came to (<see cref="BookingBalanceCharger"/>).
/// </summary>
/// <param name="Status">What happened.</param>
/// <param name="Message">Why nothing was charged, to show as it is; <see langword="null"/> when the payment was taken or is
/// being processed.</param>
public sealed record BookingBalanceChargeResult(BookingBalanceChargeStatus Status, string Message = null);

/// <summary>
/// The ways charging a booking balance ends.
/// </summary>
public enum BookingBalanceChargeStatus
{
    /// <summary>
    /// The payment was taken.
    /// </summary>
    Charged,

    /// <summary>
    /// The payment was sent and is being processed. The balance is paid once it clears.
    /// </summary>
    Processing,

    /// <summary>
    /// Nothing was left to charge: the balance was paid, waived or canceled meanwhile.
    /// </summary>
    NotOwed,

    /// <summary>
    /// The payment wasn't taken, and the balance is still owed.
    /// </summary>
    NotCharged,
}
