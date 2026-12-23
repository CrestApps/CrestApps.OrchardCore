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
/// What an invoice of an agreement isn't charged for now.
/// </summary>
internal enum AgreementChargeHoldKind
{
    /// <summary>Nothing.</summary>
    None,

    /// <summary>The agreement is collected by hand, bills someone else, or is gone.</summary>
    ByHand,

    /// <summary>Days on it are to be credited first.</summary>
    Credit,

    /// <summary>Its reminders are paused.</summary>
    Paused,

    /// <summary>Its payment, or that of the invoice it revises, was returned, or someone took that one's charge off.</summary>
    Returned,
}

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
        => (await FindAsync(_services, transaction, cancellationToken)).Hold switch
        {
            AgreementChargeHoldKind.ByHand => S["The agreement this bills isn't collected automatically, or no longer from this customer."],
            AgreementChargeHoldKind.Credit => S["Days on this invoice are to be credited first."],
            AgreementChargeHoldKind.Paused => S["Payment reminders are paused, so it isn't charged until they are resumed."],
            AgreementChargeHoldKind.Returned => S["The payment was taken back, or the automatic charge was taken off, so this invoice isn't charged automatically."],
            _ => null,
        };

    /// <summary>
    /// Finds what an invoice of an agreement isn't charged for now.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="transaction">What the invoice asks for, or a part of it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What holds it, and the invoice.</returns>
    public static async Task<(AgreementChargeHoldKind Hold, Invoice Invoice)> FindAsync(IServiceProvider services, Transaction transaction, CancellationToken cancellationToken = default)
    {
        if (await InvoiceTransactionLink.FindInvoiceAsync(services.GetRequiredService<IInvoiceStore>(), transaction, cancellationToken) is not { } invoice)
        {
            return (AgreementChargeHoldKind.None, null);
        }

        var isBilled = false;

        foreach (var agreementId in AgreementInvoicesObserver.AgreementsOf(invoice))
        {
            if (await services.GetRequiredService<AgreementBillingStore>().FindByIdAsync(agreementId, cancellationToken) is not { } record)
            {
                continue;
            }

            isBilled = true;

            var agreement = await services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreementId, cancellationToken);

            if (agreement is null
                || record.CollectionMode == AgreementCollectionMode.Manual
                || AgreementBillingReader.CollectionModeOf(agreement, record) == AgreementCollectionMode.Manual
                || AgreementInvoiceBuilder.BillsSomeoneElse(invoice, agreement))
            {
                return (AgreementChargeHoldKind.ByHand, invoice);
            }

            // It was paid, and is owed again, or revises one that lost its charge. Billing takes the charge off once it looks.
            var entry = record.Invoices.Find(entry => entry.InvoiceId == invoice.ItemId);

            if (entry is { IsClosed: true } or { TakesChargeOff: true }
                || !AgreementRevisionCharge.IsSeen(entry) && await AgreementRevisionCharge.IsLostAsync(services, record, invoice, cancellationToken))
            {
                return (AgreementChargeHoldKind.Returned, invoice);
            }

            if (await AgreementBillingPayments.IsHeldAsync(services, agreement, record, invoice, cancellationToken))
            {
                return (AgreementChargeHoldKind.Credit, invoice);
            }
        }

        return (isBilled && await IsPausedAsync(services, invoice, transaction, cancellationToken) ? AgreementChargeHoldKind.Paused : AgreementChargeHoldKind.None, invoice);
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
