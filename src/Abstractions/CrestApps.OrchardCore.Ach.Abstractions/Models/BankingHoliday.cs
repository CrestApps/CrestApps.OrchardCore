namespace CrestApps.OrchardCore.Ach.Models;

/// <summary>
/// A day the Federal Reserve's ACH network does not settle: the holiday and the day it is observed.
/// </summary>
/// <param name="Name">The holiday's name.</param>
/// <param name="Date">The holiday's date.</param>
/// <param name="ObservedDate">The day banks close for it: a Sunday holiday is observed the next Monday, a Saturday
/// holiday is not moved.</param>
public sealed record BankingHoliday(string Name, DateOnly Date, DateOnly ObservedDate);
