using CrestApps.OrchardCore.Banking.BankDebits.Services;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Services;

namespace CrestApps.OrchardCore.Banking.BankDebits.Core.Handlers;

/// <summary>
/// Stops the open debits of an authorization that ended.
/// </summary>
public sealed class BankDebitAuthorizationObserver : IPaymentAuthorizationObserver
{
    private readonly IBankDebitService _debits;

    /// <summary>
    /// Initializes a new instance of the <see cref="BankDebitAuthorizationObserver"/> class.
    /// </summary>
    /// <param name="debits">The debits.</param>
    public BankDebitAuthorizationObserver(IBankDebitService debits)
    {
        _debits = debits;
    }

    /// <inheritdoc />
    public Task RevokedAsync(PaymentAuthorization authorization, CancellationToken cancellationToken = default)
        => StopAsync(authorization, cancellationToken);

    /// <inheritdoc />
    public Task ExpiredAsync(PaymentAuthorization authorization, CancellationToken cancellationToken = default)
        => StopAsync(authorization, cancellationToken);

    private Task<int> StopAsync(PaymentAuthorization authorization, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(authorization);

        return _debits.StopAsync(null, authorization.ItemId, cancellationToken);
    }
}
