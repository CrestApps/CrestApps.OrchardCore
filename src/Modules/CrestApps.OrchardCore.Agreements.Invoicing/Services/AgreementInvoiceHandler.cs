using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Keeps an invoice of an agreement collected by hand from being charged automatically, whoever drafts it, such as the
/// revision of one that was; so one that bills someone else than the agreement now does; the revision of one that lost its
/// charge for good; and one with days to credit from being charged whole. Someone who asks for a charge that isn't made is
/// told why. Bills what was on a draft again once it is deleted.
/// </summary>
internal sealed class AgreementInvoiceHandler : CatalogEntryHandlerBase<Invoice>
{
    private readonly IServiceProvider _services;
    private readonly IStringLocalizer S;

    // Resolved when needed: the agreements' services use the invoice manager, whose handlers include this one.
    public AgreementInvoiceHandler(IServiceProvider services, IStringLocalizer<AgreementInvoiceHandler> stringLocalizer)
    {
        _services = services;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override async Task ValidatingAsync(ValidatingContext<Invoice> context, CancellationToken cancellationToken = default)
    {
        if (context.Model is not { AutoCharge: true, Status: InvoiceStatus.Draft or InvoiceStatus.PendingApproval } invoice)
        {
            return;
        }

        var reason = await FindOffAsync(invoice, cancellationToken) switch
        {
            AgreementChargeHoldKind.ByHand => S["This invoice bills an agreement that is collected by hand, or bills another customer than the agreement does, so it can't be charged automatically. Leave the charge off, or change how the agreement is collected."],
            AgreementChargeHoldKind.Returned => S["The payment of the invoice this one revises was returned, or its automatic charge was taken off, so this one can't be charged automatically either. Clear the box. After you issue the invoice, send it or its share link so that the customer pays it, or record the payment."],
            _ => null,
        };

        if (reason is not null)
        {
            context.Result.Fail(new ValidationResult(reason, [nameof(Invoice.AutoCharge)]));
        }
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
        if (invoice is { AutoCharge: true, Status: InvoiceStatus.Draft or InvoiceStatus.PendingApproval } && await FindOffAsync(invoice, cancellationToken) != AgreementChargeHoldKind.None)
        {
            invoice.AutoCharge = false;
        }
    }

    // Why an invoice that isn't issued yet gets no automatic charge.
    private async Task<AgreementChargeHoldKind> FindOffAsync(Invoice invoice, CancellationToken cancellationToken)
    {
        foreach (var agreementId in AgreementInvoicesObserver.AgreementsOf(invoice))
        {
            if (await _services.GetRequiredService<AgreementBillingStore>().FindByIdAsync(agreementId, cancellationToken) is not { } record)
            {
                continue;
            }

            // First: it isn't charged however the agreement is collected.
            if (await AgreementRevisionCharge.IsLostAsync(_services, record, invoice, cancellationToken))
            {
                return AgreementChargeHoldKind.Returned;
            }

            if (await _services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreementId, cancellationToken) is not { } agreement
                || AgreementBillingReader.CollectionModeOf(agreement, record) == AgreementCollectionMode.Manual
                || AgreementInvoiceBuilder.BillsSomeoneElse(invoice, agreement))
            {
                return AgreementChargeHoldKind.ByHand;
            }

            if ((!string.IsNullOrEmpty(invoice.RevisionOfId) || record.Invoices.Exists(entry => entry.InvoiceId == invoice.ItemId))
                && await AgreementBillingPayments.IsHeldAsync(_services, agreement, record, invoice, cancellationToken))
            {
                return AgreementChargeHoldKind.Credit;
            }
        }

        return AgreementChargeHoldKind.None;
    }
}
