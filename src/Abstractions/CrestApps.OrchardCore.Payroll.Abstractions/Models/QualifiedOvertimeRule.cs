namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// When overtime pay is qualified overtime compensation, from the federal income tax rule of the pay date.
/// </summary>
/// <param name="WeekHours">The hours of a week after which it is, such as 40.</param>
/// <param name="Premium">The part of the regular rate that is qualified for each hour after them, such as 0.5.</param>
public sealed record QualifiedOvertimeRule(decimal WeekHours, decimal Premium);
