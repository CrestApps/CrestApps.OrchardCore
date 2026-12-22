namespace CrestApps.OrchardCore.Agreements.Models;

/// <summary>
/// An agreement's profitability for a period (plan M09 C): billed revenue against cost, in the agreement's currency.
/// </summary>
public sealed class AgreementProfitability
{
    /// <summary>Gets or sets why it can't be computed (<c>invalid-period</c>, <c>currency-mismatch</c>, <c>negative-minutes</c>).</summary>
    public string Error { get; set; }

    /// <summary>Gets or sets the currency.</summary>
    public string Currency { get; set; }

    /// <summary>Gets or sets the billed revenue.</summary>
    public decimal Revenue { get; set; }

    /// <summary>Gets or sets the billed revenue by kind (Addition, Milestone, Overage, Time, Expense, Part), kinds with a total only.</summary>
    public IReadOnlyDictionary<string, decimal> RevenueByKind { get; set; } = new Dictionary<string, decimal>();

    /// <summary>Gets or sets the cost.</summary>
    public decimal Cost { get; set; }

    /// <summary>Gets or sets the cost of time.</summary>
    public decimal TimeCost { get; set; }

    /// <summary>Gets or sets the cost of expenses.</summary>
    public decimal ExpenseCost { get; set; }

    /// <summary>Gets or sets the cost of parts.</summary>
    public decimal PartsCost { get; set; }

    /// <summary>Gets or sets revenue less cost.</summary>
    public decimal GrossProfit { get; set; }

    /// <summary>Gets or sets the minutes of time in the period.</summary>
    public decimal Minutes { get; set; }

    /// <summary>Gets or sets revenue per hour of time; <see langword="null"/> without time.</summary>
    public decimal? EffectiveHourlyRate { get; set; }

    /// <summary>Gets or sets the margin in percent; <see langword="null"/> without revenue.</summary>
    public decimal? MarginPercent { get; set; }
}