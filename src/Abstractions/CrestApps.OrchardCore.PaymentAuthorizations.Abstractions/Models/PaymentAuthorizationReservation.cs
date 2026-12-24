namespace CrestApps.OrchardCore.PaymentAuthorizations.Models;

/// <summary>
/// The answer to <see cref="Services.IPaymentAuthorizationService.ReserveAsync"/>.
/// </summary>
public sealed class PaymentAuthorizationReservation
{
    /// <summary>
    /// Gets the authorization that allows the charge, or <see langword="null"/> when none does.
    /// </summary>
    public PaymentAuthorization Authorization { get; init; }

    /// <summary>
    /// Gets the charge as it was counted, or <see langword="null"/>.
    /// </summary>
    public PaymentAuthorizationUse Use { get; init; }

    /// <summary>
    /// Gets a value indicating whether another charge of the payer was being checked, so this one was not. Try it again
    /// in a moment.
    /// </summary>
    public bool IsBusy { get; init; }

    /// <summary>
    /// Gets a value indicating whether the authorization still allows the charge, but this period's charges are used up. Try
    /// it again in the next period.
    /// </summary>
    public bool IsLimitReached { get; init; }

    /// <summary>
    /// Gets a value indicating whether the charge may be sent.
    /// </summary>
    public bool Succeeded => Authorization is not null && Use is not null;
}
