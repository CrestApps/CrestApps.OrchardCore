using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// The sections of an estimate that are sold as an order, and what they leave to invoice: a section is paid with its order
/// or on an invoice of the estimate, never on both. A section that became something else, such as a project, is invoiced
/// like the rest.
/// </summary>
public static class EstimateOrders
{
    /// <summary>
    /// Tells whether a conversion target makes an order.
    /// </summary>
    /// <param name="target">The name of the target.</param>
    public static bool IsOrder(string target)
        => string.Equals(target, InvoicingConstants.OrderReferenceType, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the sections that became an order.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    public static IReadOnlyList<EstimateSection> GetOrdered(Estimate estimate)
    {
        ArgumentNullException.ThrowIfNull(estimate);

        var ordered = estimate.Conversions
            .Where(conversion => conversion.Status == EstimateConversionStatus.Done && IsOrder(conversion.Target))
            .Select(conversion => conversion.SectionId)
            .ToHashSet(StringComparer.Ordinal);

        return ordered.Count == 0 ? [] : [.. EstimateSections.Of(estimate).Where(section => ordered.Contains(section.Id))];
    }

    /// <summary>
    /// Gets the sections with something billed once that accepting the estimate turns into an order.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    public static IReadOnlyList<EstimateSection> GetOrderedOnAcceptance(Estimate estimate)
        => [.. EstimateSections.Of(estimate).Where(section => IsOrder(section.ConversionTarget) && BilledOnce(section).Any())];

    /// <summary>
    /// Gets the sections of an accepted estimate that should have become an order and didn't, and that no invoice bills
    /// either.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <param name="invoicedPercents">How much of each line is invoiced, by line id.</param>
    public static IReadOnlyList<EstimateSection> GetNeitherOrderedNorInvoiced(Estimate estimate, IReadOnlyDictionary<string, decimal> invoicedPercents)
    {
        ArgumentNullException.ThrowIfNull(estimate);
        ArgumentNullException.ThrowIfNull(invoicedPercents);

        if (estimate.Status is not (EstimateStatus.Accepted or EstimateStatus.Invoiced))
        {
            return [];
        }

        var tried = estimate.Conversions.Where(conversion => IsOrder(conversion.Target)).ToLookup(conversion => conversion.SectionId, StringComparer.Ordinal);

        return [.. EstimateSections.Of(estimate).Where(section =>
            (IsOrder(section.ConversionTarget) || tried.Contains(section.Id)) &&
            !tried[section.Id].Any(conversion => conversion.Status == EstimateConversionStatus.Done) &&
            BilledOnce(section).Any() &&
            BilledOnce(section).All(line => invoicedPercents.GetValueOrDefault(line.Id) <= 0m))];
    }

    /// <summary>
    /// Gets the lines an invoice of the estimate holds: its one-time lines without the sections left out.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <param name="leftOut">The sections left out, because they are paid with their order.</param>
    public static IReadOnlyList<DocumentLine> GetLinesToInvoice(Estimate estimate, IReadOnlyCollection<EstimateSection> leftOut)
    {
        ArgumentNullException.ThrowIfNull(leftOut);

        var without = leftOut.SelectMany(section => section.Lines.Append(section.Heading)).ToHashSet();

        return [.. EstimateSections.OneTimeLines(estimate).Where(line => !without.Contains(line))];
    }

    /// <summary>
    /// Works out what an invoice of the estimate comes to without the sections left out.
    /// </summary>
    /// <param name="calculator">The document calculator.</param>
    /// <param name="estimate">The estimate, calculated.</param>
    /// <param name="leftOut">The sections left out.</param>
    /// <param name="settings">The invoicing settings, for cash rounding.</param>
    /// <param name="cancellationToken">A token to cancel the calculation.</param>
    public static async Task<decimal> GetTotalToInvoiceAsync(IDocumentCalculator calculator, Estimate estimate, IReadOnlyCollection<EstimateSection> leftOut, InvoicingSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(estimate);
        ArgumentNullException.ThrowIfNull(leftOut);

        if (leftOut.Count == 0)
        {
            return estimate.Totals?.Total ?? 0m;
        }

        var invoice = new Invoice { BillTo = estimate.BillTo, Currency = estimate.Currency, PricesIncludeTax = estimate.PricesIncludeTax };

        Fill(invoice, estimate, leftOut);
        await InvoiceCalculation.ApplyAsync(calculator, invoice, settings, issueDate: null, cancellationToken);

        return invoice.Totals.Total;
    }

    /// <summary>
    /// Puts the lines and charges of the estimate on its invoice, without the sections left out and their share of the
    /// discounts. Shipping and surcharges are the estimate's own: no order takes them over, so the invoice bills them.
    /// </summary>
    internal static void Fill(Invoice invoice, Estimate estimate, IReadOnlyCollection<EstimateSection> leftOut)
    {
        var lines = GetLinesToInvoice(estimate, leftOut);

        invoice.Lines = [.. lines.Select(line => DefaultEstimateCommandService.CopyLine(line, keepId: false))];

        if (leftOut.Count == 0)
        {
            invoice.Charges = [.. estimate.Charges.Select(DefaultEstimateCommandService.CopyCharge)];

            return;
        }

        var kept = lines.Select(line => line.Id).ToHashSet(StringComparer.Ordinal);

        invoice.Charges = [.. GetCharges(estimate, line => (0m, kept.Contains(line.Id) ? 100m : 0m), withFees: true)];
    }

    /// <summary>
    /// Gets the charges of an invoice of a part of the estimate. A discount of a percent is the same percent of the part.
    /// Of a discount of an amount, the part takes off what its lines had of it, so all parts together, with the orders made
    /// of the rest, take off what the customer accepted.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <param name="percentsOf">The percents of a line the part bills, from and to: 30 to 100 bills the last 70%.</param>
    /// <param name="withFees">Whether the part bills the estimate's shipping and surcharges too.</param>
    internal static IEnumerable<DocumentCharge> GetCharges(Estimate estimate, Func<DocumentLine, (decimal From, decimal To)> percentsOf, bool withFees)
    {
        var currency = estimate.Currency?.Trim().ToUpperInvariant();
        var lines = EstimateSections.OneTimeLines(estimate)
            .Where(line => line.HasAmount)
            .Select(line => (Line: line, Amount: DocumentCalculator.AmountOf(line, currency)))
            .Where(entry => entry.Amount > 0m)
            .ToList();

        foreach (var charge in estimate.Charges.Where(charge => charge is not null && (withFees || charge.Kind == DocumentChargeKind.Discount)))
        {
            var copy = DefaultEstimateCommandService.CopyCharge(charge);

            if (charge.Kind == DocumentChargeKind.Discount && charge.Amount is { } amount)
            {
                // Spread over the lines as the calculator spreads it.
                var whole = Math.Min(CurrencyScale.Round(Math.Abs(amount), currency), lines.Sum(entry => entry.Amount));
                var shares = MoneyAllocation.Allocate(whole, [.. lines.Select(entry => entry.Amount)], currency);

                copy.Amount = lines
                    .Select((entry, index) => (Share: shares[index], Percents: percentsOf(entry.Line)))
                    .Sum(entry => CurrencyScale.Round(entry.Share * entry.Percents.To / 100m, currency) - CurrencyScale.Round(entry.Share * entry.Percents.From / 100m, currency));

                if (copy.Amount <= 0m)
                {
                    continue;
                }
            }

            yield return copy;
        }
    }

    private static IEnumerable<DocumentLine> BilledOnce(EstimateSection section)
        => section.IncludedLines.Where(line => line.HasAmount && !EstimateSections.IsRecurring(line));
}
