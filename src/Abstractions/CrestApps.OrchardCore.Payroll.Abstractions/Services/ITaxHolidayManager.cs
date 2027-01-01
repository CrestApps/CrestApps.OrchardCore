using CrestApps.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Services;

/// <summary>
/// Manages the legal holidays that move a tax deposit.
/// </summary>
public interface ITaxHolidayManager : ICatalogManager<TaxHoliday>
{
    /// <summary>
    /// Lists every holiday.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The holidays.</returns>
    Task<IReadOnlyList<TaxHoliday>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the names of the calendars the holidays are of.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The names, in order.</returns>
    Task<IReadOnlyList<string>> ListCalendarsAsync(CancellationToken cancellationToken = default);
}
