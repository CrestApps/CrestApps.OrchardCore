using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Invoicing.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// Says what an estimate comes to in one line: what is paid once and what is paid each month, quarter or year. The
/// totals of an estimate (<see cref="InvoicingDocument.Totals"/>) hold its one-time lines only, so on their own they say
/// that an offer of a monthly price costs nothing.
/// </summary>
public sealed class EstimateAmountText
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="EstimateAmountText"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The localizer.</param>
    public EstimateAmountText(IStringLocalizer<EstimateAmountText> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <summary>
    /// Says what an estimate comes to: <c>USD 500.00</c>, <c>USD 995.45 each month</c>, or
    /// <c>USD 500.00 once, USD 995.45 each month</c>.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <returns>The amounts.</returns>
    public string Describe(Estimate estimate)
    {
        ArgumentNullException.ThrowIfNull(estimate);

        var oneTime = estimate.Totals?.Total ?? 0m;
        var recurring = DescribeRecurring(estimate);

        if (recurring.Length == 0)
        {
            return CurrencyFormat.WithCode(oneTime, estimate.Currency);
        }

        return oneTime == 0m
            ? recurring
            : S["{0} once, {1}", CurrencyFormat.WithCode(oneTime, estimate.Currency), recurring].Value;
    }

    /// <summary>
    /// Says what the recurring lines of an estimate come to, for example <c>USD 995.45 each month, USD 1,200.00 each year</c>.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <returns>The amounts, or an empty text without recurring lines.</returns>
    public string DescribeRecurring(Estimate estimate)
    {
        ArgumentNullException.ThrowIfNull(estimate);

        return string.Join(", ", (estimate.RecurringTotals ?? []).Select(total => Each(total.Frequency, CurrencyFormat.WithCode(total.Total, estimate.Currency))));
    }

    private string Each(EstimateRecurringFrequency frequency, string amount)
        => frequency switch
        {
            EstimateRecurringFrequency.Quarter => S["{0} each quarter", amount].Value,
            EstimateRecurringFrequency.Year => S["{0} each year", amount].Value,
            _ => S["{0} each month", amount].Value,
        };
}
