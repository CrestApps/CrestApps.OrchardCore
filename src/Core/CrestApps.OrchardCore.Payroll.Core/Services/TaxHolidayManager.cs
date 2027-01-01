using CrestApps.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// The default <see cref="ITaxHolidayManager"/>.
/// </summary>
public sealed class TaxHolidayManager : CatalogManager<TaxHoliday>, ITaxHolidayManager
{
    private readonly TaxHolidayStore _store;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxHolidayManager"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="handlers">The handlers.</param>
    /// <param name="logger">The logger.</param>
    public TaxHolidayManager(TaxHolidayStore store, IEnumerable<ICatalogEntryHandler<TaxHoliday>> handlers, ILogger<CatalogManager<TaxHoliday>> logger)
        : base(store, handlers, logger)
    {
        _store = store;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TaxHoliday>> ListAsync(CancellationToken cancellationToken = default)
        => [.. await _store.GetAllAsync(cancellationToken)];

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> ListCalendarsAsync(CancellationToken cancellationToken = default)
        => [.. (await ListAsync(cancellationToken)).Select(holiday => holiday.Calendar).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal)];
}
