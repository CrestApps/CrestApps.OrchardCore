using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Keeps an invoice of an agreement collected by hand from being charged automatically, whoever drafts it, such as the
/// revision of one that was; so one that bills someone else than the agreement now does; and one with days to credit from
/// being charged whole. Bills what was on a draft again once it is deleted.
/// </summary>
internal sealed class AgreementInvoiceHandler : CatalogEntryHandlerBase<Invoice>
{
    private readonly IServiceProvider _services;

    // Resolved when needed: the agreements' services use the invoice manager, whose handlers include this one.
    public AgreementInvoiceHandler(IServiceProvider services)
    {
        _services = services;
    }

    /// <inheritdoc/>
    public override Task CreatingAsync(CreatingContext<Invoice> context, CancellationToken cancellationToken = default)
        => CheckAsync(context.Model, cancellationToken);

    /// <inheritdoc/>
    public override Task UpdatingAsync(UpdatingContext<Invoice> context, CancellationToken cancellationToken = default)
        => CheckAsync(context.Model, cancellationToken);

    /// <inheritdoc/>
    public override Task DeletedAsync(DeletedContext<Invoice> context, CancellationToken cancellationToken = default)
        => AgreementInvoicesObserver.LookAgain(context.Model);

    private async Task CheckAsync(Invoice invoice, CancellationToken cancellationToken)
    {
        if (invoice is not { AutoCharge: true, Status: InvoiceStatus.Draft or InvoiceStatus.PendingApproval })
        {
            return;
        }

        foreach (var agreementId in AgreementInvoicesObserver.AgreementsOf(invoice))
        {
            if (await _services.GetRequiredService<AgreementBillingStore>().FindByIdAsync(agreementId, cancellationToken) is { } record
                && (await _services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreementId, cancellationToken) is not { } agreement
                    || AgreementBillingReader.CollectionModeOf(agreement, record) == AgreementCollectionMode.Manual
                    || AgreementInvoiceBuilder.BillsSomeoneElse(invoice, agreement)
                    || (!string.IsNullOrEmpty(invoice.RevisionOfId) || record.Invoices.Exists(entry => entry.InvoiceId == invoice.ItemId))
                        && await AgreementBillingPayments.IsHeldAsync(_services, agreement, record, invoice, cancellationToken)))
            {
                invoice.AutoCharge = false;

                return;
            }
        }
    }
}
