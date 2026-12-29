using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// Works out the amounts of an estimate: the one-time totals of the one-time lines in the offer, with the document's
/// charges, the totals of its recurring lines per frequency, and the amount of each optional line left out, so every line
/// shows what it costs.
/// </summary>
public static class EstimateCalculation
{
    /// <summary>
    /// Runs the line pricers, then calculates the estimate and stores its tax breakdown and totals on it: what a draft is
    /// saved and sent with.
    /// </summary>
    /// <param name="calculator">The document calculator.</param>
    /// <param name="pricers">The estimate line pricers.</param>
    /// <param name="estimate">The estimate.</param>
    /// <param name="settings">The invoicing settings, for cash rounding.</param>
    /// <param name="issueDate">The date the taxes are worked out for.</param>
    /// <param name="cancellationToken">A token to cancel the calculation.</param>
    /// <returns>A task.</returns>
    public static async Task ApplyAsync(
        IDocumentCalculator calculator,
        IEnumerable<IEstimateLinePricer> pricers,
        Estimate estimate,
        InvoicingSettings settings,
        DateOnly? issueDate,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(estimate);

        foreach (var pricer in pricers ?? [])
        {
            await pricer.PriceAsync(estimate, cancellationToken);
        }

        await ApplyAsync(calculator, estimate, settings, issueDate, cancellationToken);
    }

    /// <summary>
    /// Calculates the estimate at the prices its lines have, and stores its tax breakdown and totals on it.
    /// </summary>
    /// <param name="calculator">The document calculator.</param>
    /// <param name="estimate">The estimate.</param>
    /// <param name="settings">The invoicing settings, for cash rounding.</param>
    /// <param name="issueDate">The date the taxes are worked out for.</param>
    /// <param name="cancellationToken">A token to cancel the calculation.</param>
    /// <returns>A task.</returns>
    public static async Task ApplyAsync(
        IDocumentCalculator calculator,
        Estimate estimate,
        InvoicingSettings settings,
        DateOnly? issueDate,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(calculator);
        ArgumentNullException.ThrowIfNull(estimate);

        Normalize(estimate);

        // The one-time lines in the offer, with the document's charges: the estimate's totals.
        var oneTime = InvoiceCalculation.CreateContext(estimate, settings, issueDate);
        oneTime.Lines = [.. EstimateSections.OneTimeLines(estimate)];

        var calculation = await calculator.CalculateAsync(oneTime, cancellationToken);

        estimate.Taxes = calculation.Taxes;
        estimate.Totals = calculation.Totals;

        // The recurring lines in the offer, per frequency: what is billed each period, without the document's charges.
        var recurring = new List<EstimateRecurringTotal>();
        var monthly = 0m;

        foreach (var group in EstimateSections.RecurringLines(estimate).GroupBy(FrequencyOf).OrderBy(group => group.Key))
        {
            var context = InvoiceCalculation.CreateContext(estimate, settings, issueDate);
            context.Lines = [.. group];
            context.Charges = [];
            context.CashRoundingIncrement = null;

            var totals = (await calculator.CalculateAsync(context, cancellationToken)).Totals;

            recurring.Add(new EstimateRecurringTotal
            {
                Frequency = group.Key,
                Subtotal = totals.Subtotal,
                TaxTotal = totals.TaxTotal,
                Total = totals.Total,
            });

            monthly += totals.Total / EstimateSections.MonthsOf(group.Key);
        }

        estimate.RecurringTotals = recurring;
        estimate.MonthlyRecurringTotal = string.IsNullOrWhiteSpace(estimate.Currency) ? Math.Round(monthly, 2, MidpointRounding.AwayFromZero) : CurrencyScale.Round(monthly, estimate.Currency.Trim().ToUpperInvariant());

        // The lines left out still show their amounts, worked out on their own.
        var leftOut = EstimateSections.LeftOutLines(estimate).ToList();

        if (leftOut.Count > 0)
        {
            var context = InvoiceCalculation.CreateContext(estimate, settings, issueDate);
            context.Lines = leftOut;
            context.Charges = [];
            context.CashRoundingIncrement = null;

            await calculator.CalculateAsync(context, cancellationToken);
        }
    }

    /// <summary>
    /// Gets how often a recurring line is billed: its own frequency, else monthly.
    /// </summary>
    /// <param name="line">The line.</param>
    public static EstimateRecurringFrequency FrequencyOf(DocumentLine line)
        => line?.EstimateOptions?.Recurrence?.Frequency ?? EstimateRecurringFrequency.Month;

    // A recurring line always says how it recurs; options that say nothing are dropped.
    private static void Normalize(Estimate estimate)
    {
        foreach (var line in estimate.Lines ?? [])
        {
            if (line is null)
            {
                continue;
            }

            if (line.Kind == DocumentLineKind.Recurring)
            {
                line.EstimateOptions ??= new EstimateLineOptions();
                line.EstimateOptions.Recurrence ??= new EstimateRecurrence();
            }
            else if (line.EstimateOptions is not null)
            {
                line.EstimateOptions.Recurrence = null;
            }

            if (line.Kind != DocumentLineKind.Labor && line.EstimateOptions is not null)
            {
                line.EstimateOptions.WorkRoleId = null;
                line.EstimateOptions.TimeStageId = null;
                line.EstimateOptions.RatedUnitPrice = null;
                line.EstimateOptions.RateCardId = null;
            }

            if (line.Kind != DocumentLineKind.Section && line.EstimateOptions is not null)
            {
                line.EstimateOptions.ConversionTarget = null;
            }

            if (line.EstimateOptions is { Optional: false, Recurrence: null, WorkRoleId: null, UnitCost: null, ConversionTarget: null })
            {
                line.EstimateOptions = null;
            }
        }
    }
}
