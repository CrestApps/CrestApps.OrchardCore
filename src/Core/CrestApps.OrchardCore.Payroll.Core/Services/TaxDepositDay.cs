namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// What the pay of one day owes an agency.
/// </summary>
/// <param name="Day">The pay date.</param>
/// <param name="Employee">The employees' taxes.</param>
/// <param name="Employer">The employer's taxes.</param>
/// <param name="Currency">The currency.</param>
public sealed record TaxDepositDay(DateOnly Day, decimal Employee, decimal Employer, string Currency);
