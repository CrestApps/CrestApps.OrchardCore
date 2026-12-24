using CrestApps.OrchardCore.Ach.Models;

namespace CrestApps.OrchardCore.Ach.Services;

/// <summary>
/// The days the ACH network settles entries: weekdays that are not a holiday the banks observe.
/// </summary>
public interface IBankingCalendar
{
    /// <summary>
    /// Returns the holidays of a year, in date order.
    /// </summary>
    /// <param name="year">The year.</param>
    /// <returns>The holidays and the days they are observed.</returns>
    IReadOnlyList<BankingHoliday> GetHolidays(int year);

    /// <summary>
    /// Returns whether banks are closed for a holiday on a day.
    /// </summary>
    /// <param name="date">The day.</param>
    /// <returns><see langword="true"/> when the day is the observed day of a holiday.</returns>
    bool IsHoliday(DateOnly date);

    /// <summary>
    /// Returns whether entries settle on a day.
    /// </summary>
    /// <param name="date">The day.</param>
    /// <returns><see langword="true"/> for a weekday that is not an observed holiday.</returns>
    bool IsBusinessDay(DateOnly date);

    /// <summary>
    /// Returns the first business day after a day.
    /// </summary>
    /// <param name="date">The day.</param>
    /// <returns>The next business day.</returns>
    DateOnly NextBusinessDay(DateOnly date);

    /// <summary>
    /// Returns the business day a number of business days from a day.
    /// </summary>
    /// <param name="date">The day to count from.</param>
    /// <param name="businessDays">How many business days to move; a negative number moves back.</param>
    /// <returns>The day; the day itself for 0.</returns>
    DateOnly AddBusinessDays(DateOnly date, int businessDays);

    /// <summary>
    /// Returns the day entries with an effective date settle: the effective date when it is a business day, and the
    /// next business day otherwise.
    /// </summary>
    /// <param name="effectiveDate">The effective entry date of the batch.</param>
    /// <returns>The settlement date.</returns>
    DateOnly GetSettlementDate(DateOnly effectiveDate);
}
