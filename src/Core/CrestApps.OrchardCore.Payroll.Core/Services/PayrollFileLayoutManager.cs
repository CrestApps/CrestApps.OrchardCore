using CrestApps.Core.Services;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// The default <see cref="IPayrollFileLayoutManager"/>.
/// </summary>
public sealed class PayrollFileLayoutManager : CatalogManager<PayrollFileLayout>, IPayrollFileLayoutManager
{
    private readonly PayrollFileLayoutStore _store;

    /// <summary>
    /// Initializes a new instance of the <see cref="PayrollFileLayoutManager"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="handlers">The handlers.</param>
    /// <param name="logger">The logger.</param>
    public PayrollFileLayoutManager(PayrollFileLayoutStore store, IEnumerable<ICatalogEntryHandler<PayrollFileLayout>> handlers, ILogger<CatalogManager<PayrollFileLayout>> logger)
        : base(store, handlers, logger)
    {
        _store = store;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<PayrollFileLayout>> ListAsync(CancellationToken cancellationToken = default)
        => [.. await _store.GetAllAsync(cancellationToken)];

    /// <inheritdoc />
    public async Task<PayrollFileLayout> FindForAsync(PayrollFileLayoutFormat format, string file, int year, CancellationToken cancellationToken = default)
        => PayrollFileLayoutReader.Find(await ListAsync(cancellationToken), format, file, year);
}
