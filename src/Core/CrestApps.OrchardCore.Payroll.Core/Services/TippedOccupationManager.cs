using CrestApps.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// The default <see cref="ITippedOccupationManager"/>.
/// </summary>
public sealed class TippedOccupationManager : CatalogManager<TippedOccupation>, ITippedOccupationManager
{
    private readonly TippedOccupationStore _store;

    /// <summary>
    /// Initializes a new instance of the <see cref="TippedOccupationManager"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="handlers">The handlers.</param>
    /// <param name="logger">The logger.</param>
    public TippedOccupationManager(TippedOccupationStore store, IEnumerable<ICatalogEntryHandler<TippedOccupation>> handlers, ILogger<CatalogManager<TippedOccupation>> logger)
        : base(store, handlers, logger)
    {
        _store = store;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TippedOccupation>> ListAsync(CancellationToken cancellationToken = default)
        => [.. await _store.GetAllAsync(cancellationToken)];
}
