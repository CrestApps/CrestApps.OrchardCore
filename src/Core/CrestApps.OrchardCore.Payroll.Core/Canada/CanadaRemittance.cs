using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Taxation.Core.Canada;
using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

/// <summary>
/// The figures a remittance to the CRA or Revenu Québec reports for a remitting period.
/// </summary>
/// <param name="Lines">The amounts, without the lines that are zero.</param>
/// <param name="GrossPayroll">The gross pay of the people whose deductions go to the agency.</param>
/// <param name="LastPayDate">The last pay date of the period, or <see langword="null"/> without one.</param>
/// <param name="Employees">The people paid on the last pay date.</param>
public sealed record CanadaRemittance(IReadOnlyList<CanadaRemittanceLine> Lines, decimal GrossPayroll, DateOnly? LastPayDate, int Employees)
{
    /// <summary>Gets what the period owes.</summary>
    public decimal Total => Lines.Sum(line => line.Total);
}
