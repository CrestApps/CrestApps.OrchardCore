using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Looks at an invoice of an agreement once more when it is charged. Billing takes charges off and puts them back when it
/// looks at the agreement, which may be after the charge fell due: what was agreed, suspended or paused since counts here.
/// </summary>
internal sealed class AgreementChargeHold : ITransactionChargeHold
{
    private readonly IServiceProvider _services;
    private readonly IStringLocalizer S;

    // Resolved when needed: every charge of the site asks, and most have no agreement.
    public AgreementChargeHold(IServiceProvider services, IStringLocalizer<AgreementChargeHold> stringLocalizer)
    {
        _services = services;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<string> GetReasonAsync(Transaction transaction, CancellationToken cancellationToken = default)
    {
        if (await InvoiceTransactionLink.FindInvoiceAsync(_services.GetRequiredService<IInvoiceStore>(), transaction, cancellationToken) is not { } invoice)
        {
            return null;
        }

        var isBilled = false;

        foreach (var agreementId in AgreementInvoicesObserver.AgreementsOf(invoice))
        {
            if (await _services.GetRequiredService<AgreementBillingStore>().FindByIdAsync(agreementId, cancellationToken) is not { } record)
            {
                continue;
            }

            isBilled = true;

            var agreement = await _services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreementId, cancellationToken);

            if (agreement is null
                || record.CollectionMode == AgreementCollectionMode.Manual
                || AgreementBillingReader.CollectionModeOf(agreement, record) == AgreementCollectionMode.Manual
                || AgreementInvoiceBuilder.BillsSomeoneElse(invoice, agreement))
            {
                return S["The agreement this bills isn't collected automatically, or no longer from this customer."];
            }

            if (await AgreementBillingPayments.IsHeldAsync(_services, agreement, record, invoice, cancellationToken))
            {
                return S["Days on this invoice are to be credited first."];
            }
        }

        return isBilled && await IsPausedAsync(_services, invoice, transaction, cancellationToken)
            ? S["Payment reminders are paused, so it isn't charged until they are resumed."]
            : null;
    }

    /// <summary>
    /// Tells whether someone paused the reminders of what an invoice asks for, or of the customer, so it isn't charged
    /// either: they dispute it, or arranged to pay later.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="invoice">The invoice.</param>
    /// <param name="transaction">What it asks for, or a part of it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether someone did.</returns>
    public static async Task<bool> IsPausedAsync(IServiceProvider services, Invoice invoice, Transaction transaction, CancellationToken cancellationToken = default)
        => invoice.RemindersPaused
            || transaction.RemindersPaused
            || services.GetService<IPartyCollectionSettingsService>() is { } parties && (await parties.GetExclusionsAsync(cancellationToken)).AreRemindersPaused(transaction);
}
