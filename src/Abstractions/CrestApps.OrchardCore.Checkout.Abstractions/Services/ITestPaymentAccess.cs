namespace CrestApps.OrchardCore.Checkout.Services;

/// <summary>
/// Says whether the person making the current request may pay with a test payment provider that runs beside the live ones
/// (<see cref="PaymentProviderCapabilities.RequiresTestPaymentAccess"/>).
/// </summary>
public interface ITestPaymentAccess
{
    /// <summary>
    /// Returns whether the current person may use test payment providers. With no request, such as in a background task,
    /// nobody may.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<bool> IsAllowedAsync(CancellationToken cancellationToken = default);
}
