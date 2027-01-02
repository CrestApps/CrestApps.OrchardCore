using System.Globalization;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.Localization;
using OrchardCore;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// Makes the draft invoices of an estimate: all of it, its deposit, or a share of its lines. Says how much is invoiced
/// already. Runs under the estimate's lock of its caller, which saves.
/// </summary>
public sealed class EstimateInvoices
{
    private readonly IInvoiceManager _invoices;
    private readonly IInvoicePrepaymentService _prepayments;
    private readonly EstimatePricing _pricing;
    private readonly EstimateHistory _history;
    private readonly IRecordDirectory _records;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="EstimateInvoices"/> class.
    /// </summary>
    public EstimateInvoices(
        IInvoiceManager invoices,
        IInvoicePrepaymentService prepayments,
        EstimatePricing pricing,
        EstimateHistory history,
        IStringLocalizer<EstimateInvoices> stringLocalizer,
        IRecordDirectory records = null)
    {
        _invoices = invoices;
        _prepayments = prepayments;
        _pricing = pricing;
        _history = history;
        S = stringLocalizer;
        _records = records;
    }

    /// <summary>
    /// Makes the draft invoice of an estimate without the sections left out, which are paid with their order, or returns the
    /// one made already.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <param name="conversion">What to invoice.</param>
    /// <param name="leftOut">The sections left out.</param>
    /// <param name="result">Collects why it can't be made.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The invoice, or <see langword="null"/> when it can't be made.</returns>
    public async Task<Invoice> ConvertAsync(Estimate estimate, EstimateConversion conversion, IReadOnlyList<EstimateSection> leftOut, EstimateCommandResult result, CancellationToken cancellationToken = default)
    {
        var kind = conversion == EstimateConversion.Deposit ? InvoiceKind.Prepayment : InvoiceKind.Standard;

        foreach (var invoiceId in estimate.InvoiceIds)
        {
            if (await _invoices.FindByIdAsync(invoiceId, cancellationToken) is { } made && made.Kind == kind && made.Status != InvoiceStatus.Void)
            {
                result.AlreadyDone = true;

                return made;
            }
        }

        var settings = await _pricing.GetSettingsAsync();
        var invoice = await NewAsync(estimate, settings, cancellationToken);

        invoice.Kind = kind;

        if (kind == InvoiceKind.Prepayment)
        {
            var total = estimate.Totals?.Total ?? 0m;
            var amount = estimate.DepositAmount is > 0m ? estimate.DepositAmount.Value
                : estimate.DepositPercent is > 0m ? Math.Round(total * estimate.DepositPercent.Value / 100m, 2, MidpointRounding.AwayFromZero)
                : 0m;

            if (amount <= 0m)
            {
                result.Fail(S["This estimate asks for no deposit."]);

                return null;
            }

            invoice.Lines.Add(new DocumentLine
            {
                Id = IdGenerator.GenerateId(),
                Kind = DocumentLineKind.Deposit,
                Name = S["Deposit on estimate {0}", estimate.Number].Value,
                Quantity = 1m,
                UnitPrice = amount,
                SourceType = InvoicingConstants.EstimateReferenceType,
                SourceId = estimate.ItemId,
            });
        }
        else
        {
            EstimateOrders.Fill(invoice, estimate, leftOut);
            invoice.Notes = estimate.Notes;
            invoice.Terms = estimate.Terms;
            invoice.Footer = estimate.Footer;
        }

        await _pricing.CalculateAsync(invoice, settings, cancellationToken);

        if (kind == InvoiceKind.Standard)
        {
            await DeductDepositAsync(estimate, invoice, settings, cancellationToken);
            await DeductCreditsAsync(estimate, invoice, settings, cancellationToken);
        }

        if (!await CreateAsync(estimate, invoice, result, cancellationToken))
        {
            return null;
        }

        // While a section left out isn't on its order yet, the estimate isn't fully invoiced: if the order can't be made,
        // the section can still be.
        if (kind == InvoiceKind.Standard && leftOut.All(section => EstimateOrders.GetOrdered(estimate).Any(ordered => ordered.Id == section.Id)))
        {
            estimate.Status = EstimateStatus.Invoiced;
        }

        _history.Add(estimate, DocumentEventKinds.Converted, kind == InvoiceKind.Prepayment
            ? S["Its deposit was put on a draft prepayment invoice."].Value
            : leftOut.Count == 0
                ? S["Put on a draft invoice."].Value
                : S["Put on a draft invoice, without what is paid with its order: {0}.", await DescribeOrdersAsync(estimate, leftOut, cancellationToken)].Value);

        return invoice;
    }

    /// <summary>
    /// Makes a draft invoice of a share of some lines.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <param name="chosen">The percent of each line to invoice now, by the line's id.</param>
    /// <param name="result">Collects why it can't be made.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The invoice, or <see langword="null"/> when it can't be made.</returns>
    public async Task<Invoice> InvoicePartAsync(Estimate estimate, IReadOnlyDictionary<string, decimal> chosen, EstimateCommandResult result, CancellationToken cancellationToken = default)
    {
        var invoiced = await GetInvoicedPercentsAsync(estimate, cancellationToken);
        var ordered = EstimateOrders.GetOrdered(estimate);

        if (ordered.Any(section => section.Lines.Any(line => chosen.ContainsKey(line.Id))))
        {
            result.Fail(S["What is on an order already isn't invoiced too: {0}.", await DescribeOrdersAsync(estimate, ordered, cancellationToken)]);

            return null;
        }

        var settings = await _pricing.GetSettingsAsync();
        var invoice = await NewAsync(estimate, settings, cancellationToken);

        invoice.Terms = estimate.Terms;
        invoice.Footer = estimate.Footer;

        foreach (var line in EstimateSections.OneTimeLines(estimate).Where(line => line.HasAmount))
        {
            if (!chosen.TryGetValue(line.Id, out var percent))
            {
                continue;
            }

            var before = invoiced.GetValueOrDefault(line.Id);

            if (percent > 100m || before + percent > 100m)
            {
                result.Fail(S["\"{0}\" is {1}% invoiced already, so {2}% more would bill more than all of it.", line.Name, before.ToString("0.##", CultureInfo.CurrentCulture), percent.ToString("0.##", CultureInfo.CurrentCulture)]);

                continue;
            }

            var share = percent / 100m;
            var copy = EstimateCopies.CopyLine(line, keepId: false);

            copy.Quantity = Math.Round(line.Quantity * share, 6, MidpointRounding.AwayFromZero);
            copy.DiscountAmount = line.DiscountAmount is { } discount ? Math.Round(discount * share, 2, MidpointRounding.AwayFromZero) : null;
            copy.Name = S["{0} ({1}%)", line.Name, percent.ToString("0.##", CultureInfo.CurrentCulture)].Value;
            invoice.Lines.Add(copy);
        }

        if (!result.Succeeded)
        {
            return null;
        }

        if (invoice.Lines.Count == 0)
        {
            result.Fail(S["None of the lines chosen can be invoiced."]);

            return null;
        }

        invoice.Charges = [.. EstimateOrders.GetCharges(estimate, line => (invoiced.GetValueOrDefault(line.Id), invoiced.GetValueOrDefault(line.Id) + chosen.GetValueOrDefault(line.Id)), withFees: false)];

        await _pricing.CalculateAsync(invoice, settings, cancellationToken);

        if (!await CreateAsync(estimate, invoice, result, cancellationToken))
        {
            return null;
        }

        // Fully invoiced once every billable line reaches 100%.
        var billable = EstimateOrders.GetLinesToInvoice(estimate, ordered).Where(line => line.HasAmount).ToList();

        if (billable.All(line => invoiced.GetValueOrDefault(line.Id) + chosen.GetValueOrDefault(line.Id) >= 100m))
        {
            estimate.Status = EstimateStatus.Invoiced;
        }

        _history.Add(estimate, DocumentEventKinds.Converted, S["Part of it was put on a draft invoice."].Value);

        return invoice;
    }

    /// <summary>
    /// Gets the share of each line that is invoiced. The invoices that are not void count: each invoice line made from an
    /// estimate line names it, and bills its quantity over the estimate line's.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The percent, by the line's id.</returns>
    public async Task<IReadOnlyDictionary<string, decimal>> GetInvoicedPercentsAsync(Estimate estimate, CancellationToken cancellationToken = default)
    {
        var quantities = estimate.Lines.Where(line => line.Quantity != 0m).ToDictionary(line => line.Id, line => line.Quantity, StringComparer.Ordinal);
        var percents = new Dictionary<string, decimal>(StringComparer.Ordinal);

        foreach (var invoiceId in estimate.InvoiceIds)
        {
            if (await _invoices.FindByIdAsync(invoiceId, cancellationToken) is not { Kind: InvoiceKind.Standard } invoice || invoice.Status == InvoiceStatus.Void)
            {
                continue;
            }

            foreach (var line in invoice.Lines.Where(line => string.Equals(line.SourceType, InvoicingConstants.EstimateReferenceType, StringComparison.Ordinal) && line.SourceId is not null))
            {
                if (quantities.TryGetValue(line.SourceId, out var quantity))
                {
                    percents[line.SourceId] = percents.GetValueOrDefault(line.SourceId) + Math.Round(line.Quantity / quantity * 100m, 4);
                }
            }
        }

        return percents;
    }

    /// <summary>
    /// Gets whether the whole estimate, without what is on an order, was put on an invoice that is not void. Converting it
    /// again returns that invoice.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns><see langword="true"/> when it was.</returns>
    public async Task<bool> HasFullInvoiceAsync(Estimate estimate, CancellationToken cancellationToken = default)
    {
        var lines = EstimateOrders.GetLinesToInvoice(estimate, EstimateOrders.GetOrdered(estimate));

        foreach (var invoiceId in estimate.InvoiceIds)
        {
            if (await _invoices.FindByIdAsync(invoiceId, cancellationToken) is { Kind: InvoiceKind.Standard } invoice &&
                invoice.Status != InvoiceStatus.Void &&
                invoice.Lines.Count(line => string.Equals(line.SourceType, InvoicingConstants.EstimateReferenceType, StringComparison.Ordinal)) == lines.Count &&
                invoice.Lines.Where(line => string.Equals(line.SourceType, InvoicingConstants.EstimateReferenceType, StringComparison.Ordinal))
                    .All(line => estimate.Lines.FirstOrDefault(source => source.Id == line.SourceId) is { } source && source.Quantity == line.Quantity))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Gets whether an invoice of the estimate still stands.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns><see langword="true"/> when one does.</returns>
    public Task<bool> HasInvoiceAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => _invoices.HasInvoiceAsync(estimate, cancellationToken);

    /// <summary>
    /// Gets whether every line that no order bills is invoiced in full.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public async Task<bool> IsFullyInvoicedAsync(Estimate estimate, CancellationToken cancellationToken = default)
    {
        var lines = EstimateOrders.GetLinesToInvoice(estimate, EstimateOrders.GetOrdered(estimate)).Where(line => line.HasAmount).ToList();
        var invoiced = lines.Count == 0 ? null : await GetInvoicedPercentsAsync(estimate, cancellationToken);

        return invoiced is not null && lines.TrueForAll(line => invoiced.GetValueOrDefault(line.Id) >= 100m);
    }

    /// <summary>
    /// Finds why a section can't become an order: an invoice of the estimate that isn't void bills it already.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <param name="section">The section.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The reason, or <see langword="null"/>.</returns>
    public async Task<string> RefuseOrderAsync(Estimate estimate, EstimateSection section, CancellationToken cancellationToken = default)
    {
        var lineIds = section.Lines.Where(line => line.HasAmount).Select(line => line.Id).ToHashSet(StringComparer.Ordinal);

        foreach (var invoiceId in estimate.InvoiceIds)
        {
            if (await _invoices.FindByIdAsync(invoiceId, cancellationToken) is { Kind: InvoiceKind.Standard } invoice &&
                invoice.Status != InvoiceStatus.Void &&
                invoice.Lines.Any(line => string.Equals(line.SourceType, InvoicingConstants.EstimateReferenceType, StringComparison.Ordinal) && line.SourceId is not null && lineIds.Contains(line.SourceId)))
            {
                return string.IsNullOrEmpty(invoice.Number)
                    ? S["This section is on a draft invoice of the estimate already, so it can't become an order too. Take its lines off the draft, or delete the draft, first."].Value
                    : S["This section is on invoice {0} already, so it can't become an order too. Void that invoice first.", invoice.Number].Value;
            }
        }

        return null;
    }

    /// <summary>
    /// Names sections with the order each is on, such as "Hardware (order 1001)"; one that isn't on its order yet by its
    /// name.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <param name="sections">The sections.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The names.</returns>
    public async Task<string> DescribeOrdersAsync(Estimate estimate, IReadOnlyList<EstimateSection> sections, CancellationToken cancellationToken = default)
    {
        var orders = estimate.Conversions
            .Where(conversion => conversion.Status == EstimateConversionStatus.Done && EstimateOrders.IsOrder(conversion.Target))
            .Select(conversion => (conversion.SectionId, Order: RecordRef.TryParse(conversion.TargetRef, out var order) ? order : default))
            .Where(conversion => !conversion.Order.IsEmpty)
            .ToDictionary(conversion => conversion.SectionId, conversion => conversion.Order, StringComparer.Ordinal);
        var summaries = orders.Count > 0 && _records is not null
            ? await _records.GetSummariesAsync([.. orders.Values], cancellationToken)
            : new Dictionary<RecordRef, RecordSummary>();

        return string.Join(", ", sections.Select(section => orders.TryGetValue(section.Id, out var order)
            ? S["{0} (order {1})", TitleOf(section), summaries.TryGetValue(order, out var summary) && !string.IsNullOrWhiteSpace(summary.Title) ? summary.Title : order.Id].Value
            : TitleOf(section)));
    }

    /// <summary>
    /// Names the charges no order of its sections has: shipping and surcharges are the estimate's, not a section's.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <returns>A sentence, or an empty text.</returns>
    public string DescribeFeesOutsideOrders(Estimate estimate)
        => estimate.Charges.Where(charge => charge is { Kind: not DocumentChargeKind.Discount, Amount: not null and not 0m }).Select(charge => charge.Name).ToList() is { Count: > 0 } fees
            ? " " + S["These charges are on no order, so bill them yourself: {0}.", string.Join(", ", fees)].Value
            : string.Empty;

    /// <summary>
    /// Names a section.
    /// </summary>
    /// <param name="section">The section.</param>
    /// <returns>Its title.</returns>
    public string TitleOf(EstimateSection section)
        => section.Title ?? S["the main section"].Value;

    /// <summary>
    /// Gets whether an estimate without some sections has anything to invoice once.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <param name="leftOut">The sections left out.</param>
    /// <returns><see langword="true"/> when it has.</returns>
    public static bool HasOneTimeAmount(Estimate estimate, IReadOnlyList<EstimateSection> leftOut)
        => EstimateOrders.GetLinesToInvoice(estimate, leftOut).Any(line => line.HasAmount);

    private async Task<Invoice> NewAsync(Estimate estimate, InvoicingSettings settings, CancellationToken cancellationToken)
    {
        var invoice = await _invoices.NewAsync(cancellationToken: cancellationToken);

        invoice.BillTo = EstimateCopies.CopyParty(estimate.BillTo);
        invoice.Currency = estimate.Currency;
        invoice.PricesIncludeTax = estimate.PricesIncludeTax;
        invoice.PurchaseOrderNumber = estimate.PurchaseOrderNumber;
        invoice.Reference = estimate.Number;
        invoice.SourceType = InvoicingConstants.EstimateReferenceType;
        invoice.SourceId = estimate.ItemId;
        invoice.PaymentTermId = settings.DefaultPaymentTermId;
        invoice.AllowPartialPayment = settings.AllowPartialPayment;

        return invoice;
    }

    // Stores the invoice and names it on the estimate, or says why it isn't valid.
    private async Task<bool> CreateAsync(Estimate estimate, Invoice invoice, EstimateCommandResult result, CancellationToken cancellationToken)
    {
        var validation = await _invoices.ValidateAsync(invoice, cancellationToken);

        if (!validation.Succeeded)
        {
            foreach (var error in validation.Errors)
            {
                result.Fail(error.ErrorMessage);
            }

            return false;
        }

        await _invoices.CreateAsync(invoice, cancellationToken);

        estimate.InvoiceIds.Add(invoice.ItemId);

        return true;
    }

    private async Task DeductDepositAsync(Estimate estimate, Invoice invoice, InvoicingSettings settings, CancellationToken cancellationToken)
    {
        // The deposit paid on the estimate's prepayment invoices is deducted from the final invoice.
        var deducted = false;

        foreach (var invoiceId in estimate.InvoiceIds)
        {
            if (await _invoices.FindByIdAsync(invoiceId, cancellationToken) is { Kind: InvoiceKind.Prepayment, Status: InvoiceStatus.Open, AmountPaid: > 0m } prepayment)
            {
                if (await _prepayments.IsDeductedAsync(prepayment, cancellationToken))
                {
                    _history.Add(estimate, DocumentEventKinds.Note, S["The deposit paid on invoice {0} was taken off another invoice already, so it isn't taken off this one.", prepayment.Number].Value);

                    continue;
                }

                deducted |= InvoicePrepayments.AddDeduction(invoice, prepayment, S);
            }
        }

        if (deducted)
        {
            await _pricing.CalculateAsync(invoice, settings, cancellationToken);
        }
    }

    // Deducts the paid prepayments the offer promised, each at the amount the customer was shown. One that is no longer
    // there to deduct (refunded, or used on another invoice since) is left out and said in the history, for staff to settle.
    private async Task DeductCreditsAsync(Estimate estimate, Invoice invoice, InvoicingSettings settings, CancellationToken cancellationToken)
    {
        if (estimate.PrepaymentCredits is not { Count: > 0 } credits)
        {
            return;
        }

        var available = await _prepayments.ListAvailableAsync(estimate.BillTo?.Party ?? default, estimate.Currency, cancellationToken);

        foreach (var credit in credits)
        {
            var prepayment = available.FirstOrDefault(candidate => string.Equals(candidate.ItemId, credit.InvoiceId, StringComparison.Ordinal));

            if (prepayment is null ||
                prepayment.AmountPaid < credit.Amount ||
                !InvoicePrepayments.AddDeduction(invoice, prepayment, S, credit.Amount))
            {
                _history.Add(estimate, DocumentEventKinds.Note, S["The payment on invoice {0} could not be deducted from the new invoice as the offer says. Check it before you issue the invoice.", credit.InvoiceNumber].Value);

                continue;
            }

            // Each deduction is at most what is left after the one before it.
            await _pricing.CalculateAsync(invoice, settings, cancellationToken);
        }
    }
}
