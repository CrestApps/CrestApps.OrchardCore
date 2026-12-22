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
/// revision of one that was; so one that bills someone else than the agreement now does; and one with days to credit from
/// being charged whole. Someone who asks for such a charge is told why there is none. Bills what was on a draft again once
/// it is deleted.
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
        if (context.Model is { AutoCharge: true, Status: InvoiceStatus.Draft or InvoiceStatus.PendingApproval } invoice && await FindOffAsync(invoice, cancellationToken) == AgreementChargeHoldKind.ByHand)
        {
            context.Result.Fail(new ValidationResult(S["This invoice bills an agreement that is collected by hand, or bills another customer than the agreement does, so it can't be charged automatically. Leave the charge off, or change how the agreement is collected."], [nameof(Invoice.AutoCharge)]));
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
