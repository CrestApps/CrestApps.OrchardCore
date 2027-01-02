namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// One person's time sheet of a pay period.
/// </summary>
/// <param name="Staff">The key of the person.</param>
/// <param name="PeriodStart">The first day of the period.</param>
/// <param name="Status">Where it stands: Open, Submitted, Rejected or Locked.</param>
/// <param name="Hours">The hours on it, by day and pay code.</param>
/// <param name="IsPaid">Whether a finished pay run paid it.</param>
public sealed record TimesheetAnswer(
    string Staff,
    DateOnly PeriodStart,
    string Status,
    IReadOnlyDictionary<(DateOnly Day, string Code), decimal> Hours,
    bool IsPaid);
