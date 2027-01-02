using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Taxation.Core.Canada;
using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

/// <summary>
/// A line of a remittance.
/// </summary>
/// <param name="Name">The line (<see cref="CanadaRemittanceLines"/>).</param>
/// <param name="Employees">What was withheld from the employees.</param>
/// <param name="Employer">What the employer pays.</param>
public sealed record CanadaRemittanceLine(string Name, decimal Employees, decimal Employer)
{
    /// <summary>Gets both.</summary>
    public decimal Total => Employees + Employer;
}
