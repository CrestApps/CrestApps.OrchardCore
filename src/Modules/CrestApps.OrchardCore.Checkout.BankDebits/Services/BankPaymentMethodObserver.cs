using CrestApps.Core;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Checkout.BankDebits.Models;

namespace CrestApps.OrchardCore.Checkout.BankDebits.Services;

/// <summary>
/// Keeps the payment method of a bank account in step with it, in the same unit of work: it is offered once the account is
/// verified, and taken away the moment the account is closed, fails, changes hands or has to be verified again.
/// </summary>
internal sealed class BankPaymentMethodObserver : IBankAccountObserver
{
    private readonly BankPaymentMethods _methods;

    /// <summary>
    /// Initializes a new instance of the <see cref="BankPaymentMethodObserver"/> class.
    /// </summary>
    /// <param name="methods">The payment methods that stand for bank accounts.</param>
    public BankPaymentMethodObserver(BankPaymentMethods methods)
    {
        _methods = methods;
    }

    /// <inheritdoc />
    public async Task OnChangedAsync(BankAccountChange change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        var account = change.Account;

        if (!account.TryGet<BankPaymentAccount>(out var use) || use.Owner.IsEmpty)
        {
            return;
        }

        if (account.Status != BankAccountStatus.Verified || account.Owner != use.Owner || change.Has(BankAccountChangeKind.Deleted))
        {
            await _methods.RemoveAsync(use.Owner, account.ItemId, cancellationToken);

            return;
        }

        // Not on every change: a payment method its owner removed while the account stays verified must not come back.
        if (change.Has(BankAccountChangeKind.StatusChanged) || change.Has(BankAccountChangeKind.NumberChanged) || change.Has(BankAccountChangeKind.Created))
        {
            await _methods.KeepAsync(account, use.Owner, use.AddedById, cancellationToken);
        }
    }
}
