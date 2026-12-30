using System.Globalization;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Pdf;
using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Payroll.Core.TaxForms;

/// <summary>
/// A box of a printed statement.
/// </summary>
/// <param name="Label">The label.</param>
/// <param name="Amount">The amount.</param>
/// <param name="Text">The text printed instead of the amount, for a box that holds one, or <see langword="null"/>.</param>
public sealed record PayrollTaxStatementBox(string Label, decimal Amount, string Text = null);
