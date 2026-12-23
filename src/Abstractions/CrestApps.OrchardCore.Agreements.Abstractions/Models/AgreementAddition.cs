using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Agreements.Models;

/// <summary>
/// A recurring line of an agreement (plan M09 C), such as "Workstation support, per device": what is billed each period,
/// its quantity (fixed, or read from a quantity source on the billing day) and its price and cost.
/// </summary>
public sealed class AgreementAddition
{
    /// <summary>
    /// Gets or sets the line's id, unique within the agreement.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the product billed, if any.
    /// </summary>
    public string ProductId { get; set; }

    /// <summary>
    /// Gets or sets what the line says on the invoice.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the fixed quantity, used when <see cref="QuantitySource"/> is empty.
    /// </summary>
    public decimal Quantity { get; set; } = 1;

    /// <summary>
    /// Gets or sets the quantity source read on the billing day, such as the account's contact count; empty uses
    /// <see cref="Quantity"/>.
    /// </summary>
    public string QuantitySource { get; set; }

    /// <summary>
    /// Gets or sets the price of one unit for one period, in the agreement's currency.
    /// </summary>
    public decimal UnitPrice { get; set; }

    /// <summary>
    /// Gets or sets the cost of one unit for one period, in the agreement's currency.
    /// </summary>
    public decimal UnitCost { get; set; }

    /// <summary>
    /// Gets or sets how often it is billed.
    /// </summary>
    public AdditionFrequency Frequency { get; set; } = AdditionFrequency.Month;

    /// <summary>
    /// Gets or sets whether a period is billed at its start (advance) or its end (arrears).
    /// </summary>
    public AdditionTiming Timing { get; set; }

    /// <summary>
    /// Gets or sets how a period the line runs only part of is billed.
    /// </summary>
    public AdditionProRata ProRata { get; set; }

    /// <summary>
    /// Gets or sets the line's first day; empty is the agreement's.
    /// </summary>
    public DateOnly? Start { get; set; }

    /// <summary>
    /// Gets or sets the line's last day; empty is the agreement's.
    /// </summary>
    public DateOnly? End { get; set; }

    /// <summary>
    /// Gets or sets the tax category it is invoiced with; empty is the product's.
    /// </summary>
    public string TaxCategoryCode { get; set; }

    /// <summary>
    /// Gets or sets how it is taxed whatever its category, such as out of scope; empty is as its category says.
    /// </summary>
    public TaxTreatment? TaxTreatment { get; set; }

    /// <summary>
    /// Gets or sets why it is taxed so, as the invoices say.
    /// </summary>
    public string TaxTreatmentReason { get; set; }
}

/// <summary>
/// How often a recurring line is billed.
/// </summary>
public enum AdditionFrequency
{
    /// <summary>Each calendar month.</summary>
    Month,

    /// <summary>Each calendar quarter.</summary>
    Quarter,

    /// <summary>Each calendar year.</summary>
    Year,
}

/// <summary>
/// When a period of a recurring line is billed.
/// </summary>
public enum AdditionTiming
{
    /// <summary>At the start of the period.</summary>
    Advance,

    /// <summary>At the end of the period.</summary>
    Arrears,
}

/// <summary>
/// How a period a recurring line runs only part of is billed.
/// </summary>
public enum AdditionProRata
{
    /// <summary>The whole period's price.</summary>
    None,

    /// <summary>The share of the period's days the line runs.</summary>
    Daily,
}
