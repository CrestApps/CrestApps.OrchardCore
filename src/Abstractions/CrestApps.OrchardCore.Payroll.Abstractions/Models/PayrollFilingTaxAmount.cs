using System.Text.Json.Serialization;
using CrestApps.Core;
using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// A tax a person paid in a filing's period.
/// </summary>
public sealed class PayrollFilingTaxAmount
{
    /// <summary>Gets or sets the tax's code, such as US-OR-STT.</summary>
    public string TaxCode { get; set; }

    /// <summary>Gets or sets the wages the tax is on.</summary>
    public decimal Wages { get; set; }

    /// <summary>Gets or sets the tax.</summary>
    public decimal Tax { get; set; }
}
