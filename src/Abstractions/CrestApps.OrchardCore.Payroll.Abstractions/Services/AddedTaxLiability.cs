using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Services;

/// <summary>
/// A tax an employer owes that no pay statement has a line for.
/// </summary>
/// <param name="Jurisdiction">The jurisdiction it is owed to.</param>
/// <param name="Group">The deposit group, such as Unemployment.</param>
/// <param name="Day">The day it is owed for, which says the deposit period.</param>
/// <param name="Amount">The amount the employer pays.</param>
public sealed record AddedTaxLiability(string Jurisdiction, string Group, DateOnly Day, decimal Amount);
