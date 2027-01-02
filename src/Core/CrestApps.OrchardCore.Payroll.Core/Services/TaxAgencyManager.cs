using CrestApps.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// The default <see cref="ITaxAgencyManager"/>.
/// </summary>
public sealed class TaxAgencyManager : CatalogManager<TaxAgency>, ITaxAgencyManager
{
    private readonly TaxAgencyStore _store;
    private readonly ITaxHolidayManager _holidays;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxAgencyManager"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="holidays">The holidays.</param>
    /// <param name="handlers">The handlers.</param>
    /// <param name="logger">The logger.</param>
    public TaxAgencyManager(TaxAgencyStore store, ITaxHolidayManager holidays, IEnumerable<ICatalogEntryHandler<TaxAgency>> handlers, ILogger<CatalogManager<TaxAgency>> logger)
        : base(store, handlers, logger)
    {
        _store = store;
        _holidays = holidays;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TaxAgency>> ListAsync(CancellationToken cancellationToken = default)
    {
        var calendars = (await _holidays.ListAsync(cancellationToken)).ToLookup(holiday => holiday.Calendar, StringComparer.OrdinalIgnoreCase);
        var agencies = (await _store.GetAllAsync(cancellationToken)).Select(agency => agency.Copy()).ToList();

        foreach (var agency in agencies.Where(agency => TaxHolidayDates.IsCalendar(agency.Holidays)))
        {
            agency.CalendarHolidays = [.. calendars[agency.Holidays]];

            // The dates are then never late, only earlier than they could be.
            if (agency.CalendarHolidays.Count == 0 && _logger.IsEnabled(LogLevel.Warning))
            {
                _logger.LogWarning("The tax agency '{Agency}' follows the holidays of the calendar '{Calendar}', which has none. Its deposit dates only leave out weekends.", agency.Name, agency.Holidays);
            }
        }

        return agencies;
    }

    /// <inheritdoc />
    public async Task<TaxAgency> FindAsync(string jurisdiction, string group, CancellationToken cancellationToken = default)
        => (await ListAsync(cancellationToken)).FirstOrDefault(agency => agency.Code is null && agency.Group == group && string.Equals(agency.Jurisdiction, jurisdiction, StringComparison.OrdinalIgnoreCase));

    /// <inheritdoc />
    public async Task<IReadOnlyList<TaxAgency>> ListLeviesAsync(CancellationToken cancellationToken = default)
        => [.. (await ListAsync(cancellationToken)).Where(agency => agency.EmployerLevy).OrderBy(agency => agency.Name, StringComparer.CurrentCulture)];
}
