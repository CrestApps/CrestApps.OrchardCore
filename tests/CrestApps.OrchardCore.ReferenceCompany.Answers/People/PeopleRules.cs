namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// The company's rules for hours and pay, from <c>people.json</c>.
/// </summary>
/// <param name="Employer">The company as an employer.</param>
/// <param name="Schedule">How often people are paid.</param>
/// <param name="FirstPeriod">The first day of the first pay period in the tables.</param>
/// <param name="CurrentPeriod">The first day of the pay period that is still to be paid.</param>
/// <param name="Holidays">The days the company is closed.</param>
/// <param name="HolidayHours">What a full-time person is paid for such a day, in hours.</param>
/// <param name="MealAfterHours">After how many hours of a day an unpaid meal is taken off.</param>
/// <param name="MealMinutes">How long that meal is.</param>
/// <param name="WeeklyOvertimeHours">After how many hours worked in a week the rest is overtime.</param>
/// <param name="VacationDayHours">What a day of vacation or sickness counts, in hours.</param>
/// <param name="SheetsSubmittedAt">When people hand in their time sheets, on the last day of a period.</param>
/// <param name="SheetsApprovedAt">When managers approve them, on the Monday after it.</param>
/// <param name="SheetsLockedAt">When the approved ones are locked for payroll, that same Monday.</param>
public sealed record PeopleRules(
    PeopleEmployer Employer,
    PeopleSchedule Schedule,
    DateOnly FirstPeriod,
    DateOnly CurrentPeriod,
    IReadOnlyList<DateOnly> Holidays,
    decimal HolidayHours,
    decimal MealAfterHours,
    int MealMinutes,
    decimal WeeklyOvertimeHours,
    decimal VacationDayHours,
    TimeOnly SheetsSubmittedAt,
    TimeOnly SheetsApprovedAt,
    TimeOnly SheetsLockedAt);
