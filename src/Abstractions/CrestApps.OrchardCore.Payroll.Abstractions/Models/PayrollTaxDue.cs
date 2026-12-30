namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// Something an employer owes an agency on a day: a deposit to make or a form to file.
/// </summary>
/// <param name="Key">A stable key, so a reminder is sent once.</param>
/// <param name="EmployerId">The employer.</param>
/// <param name="DueDate">The day it is due.</param>
/// <param name="Title">What it is, for people.</param>
/// <param name="IsFiling">Whether it is a form to file instead of a deposit.</param>
/// <param name="Year">The year its pay is of.</param>
public sealed record PayrollTaxDue(string Key, string EmployerId, DateOnly DueDate, string Title, bool IsFiling, int Year);
