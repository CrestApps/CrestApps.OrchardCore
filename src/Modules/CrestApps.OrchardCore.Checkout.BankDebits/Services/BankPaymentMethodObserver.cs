using CrestApps.Core;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Checkout.BankDebits.Models;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Checkout.BankDebits.Services;

/// <summary>
/// Keeps the payment method of a bank account in step with it, in the same unit of work: it is offered once the account is
/// verified, can't be charged while the same account is checked again, and is taken away the moment the account is closed,
/// fails, changes hands or gets other numbers.
/// </summary>
internal sealed class BankPaymentMethodObserver : IBankAccountObserver
{
    private readonly BankPaymentMethods _methods;
    private readonly ISiteService _siteService;

    /// <summary>
    /// Initializes a new instance of the <see cref="BankPaymentMethodObserver"/> class.
    /// </summary>
    /// <param name="methods">The payment methods that stand for bank accounts.</param>
    /// <param name="siteService">The site settings.</param>
    public BankPaymentMethodObserver(BankPaymentMethods methods, ISiteService siteService)
    {
        _methods = methods;
        _siteService = siteService;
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

        if (!BankPaymentMethods.CanStandFor(account, use.Owner) || change.Has(BankAccountChangeKind.Deleted))
        {
            await _methods.RemoveAsync(use.Owner, account.ItemId, cancellationToken);

            return;
        }

        var isBeingChecked = BankPaymentMethods.IsBeingChecked(account);
        var hasMethod = await _methods.FindAsync(use.Owner, account.ItemId, cancellationToken) is not null;

        if (isBeingChecked && !hasMethod)
        {
            return;
        }

        // An authorization names the payment method. When the old one no longer counts for the numbers, the payment method gets a
        // new ID, so the authorization its owner signs next is the one that is found.
        if (change.Has(BankAccountChangeKind.NumberChanged)
            && !(account.Corrections.LastOrDefault() is { IsFromBank: true } && (await _siteService.GetSettingsAsync<BankDebitSettings>()).KeepAuthorizationAfterCorrection)
            && hasMethod)
        {
            // A person entered other numbers, which clears the corrections. Nobody checked yet whether that is the same account.
            if (isBeingChecked && account.Corrections.Count == 0)
            {
                await _methods.RemoveAsync(use.Owner, account.ItemId, cancellationToken);
            }
            else
            {
                await _methods.RenewAsync(account, use.Owner, use.AddedById, cancellationToken);
            }

            return;
        }

        // Not on every change: a payment method its owner removed while the account stays verified must not come back.
        if (change.Has(BankAccountChangeKind.StatusChanged) || change.Has(BankAccountChangeKind.Created))
        {
            await _methods.KeepAsync(account, use.Owner, use.AddedById, cancellationToken);
        }
    }
}
