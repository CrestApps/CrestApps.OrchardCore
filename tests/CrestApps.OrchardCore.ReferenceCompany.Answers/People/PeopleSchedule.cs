namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// How often people are paid: every two weeks.
/// </summary>
/// <param name="Name">Its name.</param>
/// <param name="Anchor">The first day of any pay period.</param>
/// <param name="PayDateDaysAfterPeriod">How many days after a period people are paid.</param>
/// <param name="PeriodsPerYear">In how many parts a year's salary is paid.</param>
public sealed record PeopleSchedule(
    string Name,
    DateOnly Anchor,
    int PayDateDaysAfterPeriod,
    int PeriodsPerYear);
