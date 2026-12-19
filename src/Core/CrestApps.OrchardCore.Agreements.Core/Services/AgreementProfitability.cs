using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Currencies;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// Computes an agreement's profitability for a period (plan M09 C; read model for analytics): billed revenue of every
/// kind charged to it against the cost of its time (each entry's cost rounded to the currency's minor unit), expenses and parts (each line
/// rounded), with the effective hourly rate and the margin. Pure.
/// </summary>
public static class AgreementProfitabilityCalculator
{
    /// <summary>
    /// Computes the profitability.
    /// </summary>
    /// <param name="input">The agreement's revenue and costs.</param>
    /// <returns>The profitability, or its <see cref="AgreementProfitability.Error"/>.</returns>
    public static AgreementProfitability Calculate(AgreementProfitabilityInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (input.PeriodEnd < input.PeriodStart)
        {
            return new AgreementProfitability { Error = "invalid-period" };
        }

        var currency = input.Currency;
        var amounts = input.Revenue.Select(item => item.Currency)
            .Concat(input.Time.Select(item => item.CostCurrency))
            .Concat(input.Expenses.Select(item => item.Currency))
            .Concat(input.Parts.Select(item => item.Currency));

        if (amounts.Any(itemCurrency => !string.Equals(itemCurrency, currency, StringComparison.OrdinalIgnoreCase)))
        {
            return new AgreementProfitability { Error = "currency-mismatch" };
        }

        if (input.Time.Any(item => item.Minutes < 0))
        {
            return new AgreementProfitability { Error = "negative-minutes" };
        }

        decimal Money(decimal value)
            => CurrencyScale.Round(value, currency);

        bool InPeriod(DateOnly date)
            => date >= input.PeriodStart && date <= input.PeriodEnd;

        var revenueByKind = input.Revenue
            .Where(item => item.Billed && InPeriod(item.Date))
            .GroupBy(item => item.Kind, StringComparer.Ordinal)
            .Select(group => (Kind: group.Key, Amount: group.Sum(item => item.Amount)))
            .Where(group => group.Amount != 0)
            .ToDictionary(group => group.Kind, group => group.Amount, StringComparer.Ordinal);
        var time = input.Time.Where(item => InPeriod(item.Date)).ToList();
        var timeCost = time.Sum(item => Money(item.Minutes * item.CostRate / 60m));
        var expenses = input.Expenses.Where(item => InPeriod(item.Date)).Sum(item => item.Cost);
        var parts = input.Parts.Where(item => InPeriod(item.Date)).Sum(item => Money(item.Quantity * item.UnitCost));
        var revenue = revenueByKind.Values.Sum();
        var cost = timeCost + expenses + parts;
        var minutes = time.Sum(item => item.Minutes);

        return new AgreementProfitability
        {
            Currency = currency,
            Revenue = Money(revenue),
            RevenueByKind = revenueByKind.ToDictionary(pair => pair.Key, pair => Money(pair.Value), StringComparer.Ordinal),
            Cost = Money(cost),
            TimeCost = Money(timeCost),
            ExpenseCost = Money(expenses),
            PartsCost = Money(parts),
            GrossProfit = Money(revenue - cost),
            Minutes = minutes,
            EffectiveHourlyRate = minutes == 0 ? null : Money(revenue / (minutes / 60m)),
            MarginPercent = revenue == 0 ? null : Round((revenue - cost) / revenue * 100m),
        };
    }

    private static decimal Round(decimal value)
        => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}

/// <summary>
/// What <see cref="AgreementProfitabilityCalculator"/> works on.
/// </summary>
public sealed class AgreementProfitabilityInput
{
    /// <summary>Gets or sets the agreement's currency.</summary>
    public string Currency { get; set; }

    /// <summary>Gets or sets the period's first day.</summary>
    public DateOnly PeriodStart { get; set; }

    /// <summary>Gets or sets the period's last day.</summary>
    public DateOnly PeriodEnd { get; set; }

    /// <summary>Gets the revenue lines charged to the agreement.</summary>
    public List<ProfitabilityRevenue> Revenue { get; init; } = [];

    /// <summary>Gets the time spent under the agreement.</summary>
    public List<ProfitabilityTime> Time { get; init; } = [];

    /// <summary>Gets the expenses spent under the agreement.</summary>
    public List<ProfitabilityExpense> Expenses { get; init; } = [];

    /// <summary>Gets the parts used under the agreement.</summary>
    public List<ProfitabilityPart> Parts { get; init; } = [];
}

/// <summary>A revenue line: its kind (Addition, Milestone, Overage, Time, Expense, Part), day, amount and whether billed.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="Date">The day.</param>
/// <param name="Amount">The amount; a credit is negative.</param>
/// <param name="Currency">The currency.</param>
/// <param name="Billed">Whether it was billed.</param>
public sealed record ProfitabilityRevenue(string Kind, DateOnly Date, decimal Amount, string Currency, bool Billed);

/// <summary>Time spent: its day, minutes and cost rate per hour.</summary>
/// <param name="Date">The day.</param>
/// <param name="Minutes">The minutes.</param>
/// <param name="CostRate">The cost per hour.</param>
/// <param name="CostCurrency">The cost's currency.</param>
public sealed record ProfitabilityTime(DateOnly Date, decimal Minutes, decimal CostRate, string CostCurrency);

/// <summary>An expense: its day and cost.</summary>
/// <param name="Date">The day.</param>
/// <param name="Cost">The cost.</param>
/// <param name="Currency">The currency.</param>
public sealed record ProfitabilityExpense(DateOnly Date, decimal Cost, string Currency);

/// <summary>A part used: its day, quantity and unit cost.</summary>
/// <param name="Date">The day.</param>
/// <param name="Quantity">The quantity.</param>
/// <param name="UnitCost">The unit cost.</param>
/// <param name="Currency">The currency.</param>
public sealed record ProfitabilityPart(DateOnly Date, decimal Quantity, decimal UnitCost, string Currency);
