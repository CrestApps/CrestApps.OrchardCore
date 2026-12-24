using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Taxation.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Settings;
using YesSql;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// The default <see cref="IInvoicePrepaymentService"/>.
/// </summary>
public sealed class DefaultInvoicePrepaymentService : IInvoicePrepaymentService
{
    private readonly IInvoiceManager _invoices;
    private readonly IEstimateStore _estimates;
    private readonly IDocumentCalculator _calculator;
    private readonly ISiteService _siteService;
    private readonly IDistributedLock _distributedLock;
    private readonly ISession _session;

    internal readonly IStringLocalizer S;

    public DefaultInvoicePrepaymentService(
        IInvoiceManager invoices,
        IServiceProvider services,
        IDocumentCalculator calculator,
        ISiteService siteService,
        IDistributedLock distributedLock,
        ISession session,
        IStringLocalizer<DefaultInvoicePrepaymentService> stringLocalizer)
    {
        _invoices = invoices;

        // Only a site with estimates has one: invoices work without them.
        _estimates = services.GetService<IEstimateStore>();
        _calculator = calculator;
        _siteService = siteService;
        _distributedLock = distributedLock;
        _session = session;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<InvoiceCommandResult> RequestDepositAsync(string invoiceId, decimal? percent, decimal? amount, CancellationToken cancellationToken = default)
    {
        var result = new InvoiceCommandResult();
        var invoice = string.IsNullOrEmpty(invoiceId) ? null : await _invoices.FindByIdAsync(invoiceId, cancellationToken);

        if (invoice is null)
        {
            return result.Fail(S["The invoice could not be found."]);
        }

        if (invoice.Status != InvoiceStatus.Draft || invoice.Kind != InvoiceKind.Standard)
        {
            return result.Fail(S["A deposit can only be asked for on a draft invoice."]);
        }

        var settings = await _siteService.GetSettingsAsync<InvoicingSettings>();

        // The draft's totals as the calculator works them out now; the draft itself is not saved.
        await InvoiceCalculation.ApplyAsync(_calculator, invoice, settings, issueDate: null, cancellationToken);

        var total = invoice.Totals?.Total ?? 0m;
        var deposit = percent is > 0m and <= 100m
            ? Math.Round(total * percent.Value / 100m, 2, MidpointRounding.AwayFromZero)
            : amount is > 0m ? amount.Value : 0m;

        if (deposit <= 0m || deposit > total)
        {
            return result.Fail(S["Enter a percent from 0 to 100, or an amount up to the invoice's total."]);
        }

        var prepayment = await _invoices.NewAsync(cancellationToken: cancellationToken);

        prepayment.Kind = InvoiceKind.Prepayment;
        prepayment.RelatedInvoiceId = invoice.ItemId;
        prepayment.BillTo = CopyParty(invoice.BillTo);
        prepayment.Currency = invoice.Currency;
        prepayment.PricesIncludeTax = invoice.PricesIncludeTax;
        prepayment.PurchaseOrderNumber = invoice.PurchaseOrderNumber;
        prepayment.Reference = invoice.Reference;
        prepayment.SourceType = invoice.SourceType;
        prepayment.SourceId = invoice.SourceId;
        prepayment.PaymentTermId = invoice.PaymentTermId;
        prepayment.AllowPartialPayment = invoice.AllowPartialPayment;
        prepayment.TemplateId = invoice.TemplateId;
        prepayment.Lines.Add(new DocumentLine
        {
            Id = IdGenerator.GenerateId(),
            Kind = DocumentLineKind.Deposit,
            Name = percent is > 0m
                ? S["Deposit of {0}% before the work", percent.Value.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture)].Value
                : S["Deposit before the work"].Value,
            Quantity = 1m,
            UnitPrice = deposit,
            TaxTreatment = TaxTreatment.OutOfScope,
            TaxTreatmentReason = S["Deposit; taxed on the final invoice"].Value,
            SourceType = InvoicingConstants.InvoiceReferenceType,
            SourceId = invoice.ItemId,
        });

        await InvoiceCalculation.ApplyAsync(_calculator, prepayment, settings, issueDate: null, cancellationToken);

        var validation = await _invoices.ValidateAsync(prepayment, cancellationToken);

        if (!validation.Succeeded)
        {
            foreach (var error in validation.Errors)
            {
                result.Fail(error.ErrorMessage);
            }

            return result;
        }

        await _invoices.CreateAsync(prepayment, cancellationToken);
        result.Invoice = prepayment;

        return result;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Invoice>> ListDeductibleAsync(string invoiceId, CancellationToken cancellationToken = default)
    {
        var invoice = string.IsNullOrEmpty(invoiceId) ? null : await _invoices.FindByIdAsync(invoiceId, cancellationToken);

        if (invoice is not { Status: InvoiceStatus.Draft } || invoice.Kind == InvoiceKind.Prepayment)
        {
            return [];
        }

        var candidates = new Dictionary<string, Invoice>(StringComparer.Ordinal);

        foreach (var linked in (await _invoices.PageAsync(1, 100, new InvoiceQuery { RelatedInvoiceId = invoice.ItemId }, cancellationToken)).Entries)
        {
            candidates[linked.ItemId] = linked;
        }

        if (invoice.BillTo?.Party is { IsEmpty: false } party)
        {
            var billed = await _invoices.PageAsync(1, 200, new InvoiceQuery { BillTo = [party], OnlyBillTo = true, IssuedOnly = true }, cancellationToken);

            foreach (var other in billed.Entries)
            {
                candidates.TryAdd(other.ItemId, other);
            }
        }

        var deductible = new List<Invoice>();

        foreach (var prepayment in candidates.Values.Where(IsPaidPrepayment))
        {
            if (!string.Equals(prepayment.Currency, invoice.Currency, StringComparison.OrdinalIgnoreCase) ||
                invoice.Lines.Any(line => IsDeductionOf(line, prepayment)) ||
                await IsDeductedElsewhereAsync(prepayment, invoice.ItemId, cancellationToken))
            {
                continue;
            }

            deductible.Add(prepayment);
        }

        return [.. deductible.OrderBy(prepayment => prepayment.IssuedUtc)];
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Invoice>> ListAvailableAsync(PartyRef billTo, string currency, CancellationToken cancellationToken = default)
    {
        if (billTo.IsEmpty || string.IsNullOrWhiteSpace(currency))
        {
            return [];
        }

        var billed = await _invoices.PageAsync(1, 200, new InvoiceQuery { BillTo = [billTo], OnlyBillTo = true, IssuedOnly = true }, cancellationToken);
        var available = new List<Invoice>();

        foreach (var prepayment in billed.Entries.Where(IsPaidPrepayment))
        {
            if (string.Equals(prepayment.Currency, currency.Trim(), StringComparison.OrdinalIgnoreCase) &&
                !await IsForWorkToInvoiceAsync(prepayment, cancellationToken) &&
                !await IsDeductedAsync(prepayment, cancellationToken))
            {
                available.Add(prepayment);
            }
        }

        return [.. available.OrderBy(prepayment => prepayment.IssuedUtc)];
    }

    /// <inheritdoc/>
    public Task<bool> IsDeductedAsync(Invoice prepayment, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(prepayment);

        return IsDeductedElsewhereAsync(prepayment, exceptInvoiceId: null, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<InvoiceCommandResult> DeductAsync(string invoiceId, string prepaymentInvoiceId, CancellationToken cancellationToken = default)
    {
        var (locker, locked) = await InvoicePrepayments.TryAcquireLockAsync(_distributedLock);

        if (!locked)
        {
            return new InvoiceCommandResult().Fail(S["Another invoice is being made right now. Try again in a moment."]);
        }

        await using (locker)
        {
            var result = await DeductCoreAsync(invoiceId, prepaymentInvoiceId, cancellationToken);

            if (result.Succeeded)
            {
                // Saved before the next one looks what is deducted.
                await _session.SaveChangesAsync(cancellationToken);
            }

            return result;
        }
    }

    private async Task<InvoiceCommandResult> DeductCoreAsync(string invoiceId, string prepaymentInvoiceId, CancellationToken cancellationToken)
    {
        var result = new InvoiceCommandResult();
        var invoice = string.IsNullOrEmpty(invoiceId) ? null : await _invoices.FindByIdAsync(invoiceId, cancellationToken);

        if (invoice is null)
        {
            return result.Fail(S["The invoice could not be found."]);
        }

        result.Invoice = invoice;

        if (!(await ListDeductibleAsync(invoiceId, cancellationToken)).Any(candidate => string.Equals(candidate.ItemId, prepaymentInvoiceId, StringComparison.Ordinal)))
        {
            return result.Fail(S["That deposit can't be deducted from this invoice: it is not paid, is in another currency, or was deducted already."]);
        }

        var prepayment = await _invoices.FindByIdAsync(prepaymentInvoiceId, cancellationToken);
        var settings = await _siteService.GetSettingsAsync<InvoicingSettings>();

        await InvoiceCalculation.ApplyAsync(_calculator, invoice, settings, issueDate: null, cancellationToken);

        if (!InvoicePrepayments.AddDeduction(invoice, prepayment, S))
        {
            return result.Fail(S["Nothing is left on this invoice to deduct the deposit from."]);
        }

        await InvoiceCalculation.ApplyAsync(_calculator, invoice, settings, issueDate: null, cancellationToken);
        await _invoices.UpdateAsync(invoice, cancellationToken: cancellationToken);

        return result;
    }

    private static bool IsPaidPrepayment(Invoice invoice)
        => invoice is { Kind: InvoiceKind.Prepayment, Status: InvoiceStatus.Open or InvoiceStatus.Uncollectible } && invoice.AmountPaid > 0m;

    // What was paid for work of its own that has no final invoice yet: that invoice takes it off. An estimate that is closed
    // without one gives it free.
    private async Task<bool> IsForWorkToInvoiceAsync(Invoice prepayment, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(prepayment.RelatedInvoiceId) &&
            await _invoices.FindByIdAsync(prepayment.RelatedInvoiceId, cancellationToken) is { Status: InvoiceStatus.Draft })
        {
            return true;
        }

        return _estimates is not null &&
            string.Equals(prepayment.SourceType, InvoicingConstants.EstimateReferenceType, StringComparison.Ordinal) &&
            !string.IsNullOrEmpty(prepayment.SourceId) &&
            await _estimates.FindByIdAsync(prepayment.SourceId, cancellationToken) is { Status: EstimateStatus.Draft or EstimateStatus.PendingApproval or EstimateStatus.Sent or EstimateStatus.Accepted };
    }

    // Matched by its source alone, so a line whose kind was changed in the editor still counts.
    private static bool IsDeductionOf(DocumentLine line, Invoice prepayment)
        => string.Equals(line.SourceType, InvoicePrepayments.SourceType, StringComparison.Ordinal) &&
            string.Equals(line.SourceId, prepayment.ItemId, StringComparison.Ordinal);

    // Deducted by another invoice that is not void: one of the same customer, the invoice it was asked from, or one made
    // from the same estimate.
    private async Task<bool> IsDeductedElsewhereAsync(Invoice prepayment, string exceptInvoiceId, CancellationToken cancellationToken)
    {
        var others = new List<Invoice>();

        if (prepayment.BillTo?.Party is { IsEmpty: false } party)
        {
            others.AddRange((await _invoices.PageAsync(1, 500, new InvoiceQuery { BillTo = [party], OnlyBillTo = true }, cancellationToken)).Entries);
        }

        if (!string.IsNullOrEmpty(prepayment.RelatedInvoiceId) && await _invoices.FindByIdAsync(prepayment.RelatedInvoiceId, cancellationToken) is { } related)
        {
            others.Add(related);
        }

        if (!string.IsNullOrEmpty(prepayment.SourceType) && !string.IsNullOrEmpty(prepayment.SourceId))
        {
            others.AddRange((await _invoices.PageAsync(1, 100, new InvoiceQuery { SourceType = prepayment.SourceType, SourceId = prepayment.SourceId }, cancellationToken)).Entries);
        }

        return others.Any(other =>
            !string.Equals(other.ItemId, exceptInvoiceId, StringComparison.Ordinal) &&
            other.Status != InvoiceStatus.Void &&
            other.Lines.Any(line => IsDeductionOf(line, prepayment)));
    }

    private static DocumentParty CopyParty(DocumentParty party)
        => party is null ? new DocumentParty() : new DocumentParty
        {
            Party = party.Party,
            Contact = party.Contact,
            ContactOnlyReceives = party.ContactOnlyReceives,
            ShippingAddress = party.ShippingAddress,
            TaxId = party.TaxId,
            TaxTreatment = party.TaxTreatment,
            ExemptionReason = party.ExemptionReason,
            CopyTo = [.. party.CopyTo ?? []],
        };
}

/// <summary>
/// The deduction of a paid prepayment invoice on the final invoice, shared by the prepayment service and the estimate
/// conversion.
/// </summary>
public static class InvoicePrepayments
{
    /// <summary>
    /// The source type of a line that deducts a prepayment invoice; its source id is that invoice's id.
    /// </summary>
    public const string SourceType = "Prepayment";

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Takes the lock under which prepayments are deducted: looking whether one is deducted already, and saving the invoice
    /// that deducts it, are one step. Take it before the lock of an estimate or invoice.
    /// </summary>
    /// <param name="distributedLock">The distributed lock.</param>
    /// <returns>The lock, and whether it was taken.</returns>
    public static Task<(ILocker locker, bool locked)> TryAcquireLockAsync(IDistributedLock distributedLock)
    {
        ArgumentNullException.ThrowIfNull(distributedLock);

        return distributedLock.TryAcquireLockAsync("Invoicing:Prepayments", _lockTimeout, _lockExpiration);
    }

    /// <summary>
    /// Adds the line that deducts what was paid on a prepayment invoice, at most what the invoice comes to before it.
    /// Returns <see langword="false"/> when nothing is left to deduct from.
    /// </summary>
    /// <param name="invoice">The final invoice, a draft.</param>
    /// <param name="prepayment">The paid prepayment invoice.</param>
    /// <param name="S">The localizer of the line's text.</param>
    /// <param name="maximum">The most to deduct, such as the amount an offer promised, or <see langword="null"/>.</param>
    public static bool AddDeduction(Invoice invoice, Invoice prepayment, IStringLocalizer S, decimal? maximum = null)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        ArgumentNullException.ThrowIfNull(prepayment);
        ArgumentNullException.ThrowIfNull(S);

        var before = invoice.Totals?.Total ?? 0m;
        var amount = Math.Min(Math.Min(prepayment.AmountPaid, maximum ?? prepayment.AmountPaid), before);

        if (amount <= 0m)
        {
            return false;
        }

        invoice.Lines.Add(new DocumentLine
        {
            Id = IdGenerator.GenerateId(),
            Kind = DocumentLineKind.Deposit,
            Name = S["Less the deposit paid on invoice {0}", prepayment.Number].Value,
            Quantity = 1m,
            UnitPrice = -amount,
            TaxTreatment = TaxTreatment.OutOfScope,
            TaxTreatmentReason = S["Deposit paid"].Value,
            SourceType = SourceType,
            SourceId = prepayment.ItemId,
        });

        return true;
    }
}
