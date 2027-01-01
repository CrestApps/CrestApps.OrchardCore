using CrestApps.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// The default <see cref="IGarnishmentLimitManager"/>.
/// </summary>
public sealed class GarnishmentLimitManager : CatalogManager<GarnishmentLimit>, IGarnishmentLimitManager
{
    private readonly GarnishmentLimitStore _store;

    /// <summary>
    /// Initializes a new instance of the <see cref="GarnishmentLimitManager"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="handlers">The handlers.</param>
    /// <param name="logger">The logger.</param>
    public GarnishmentLimitManager(GarnishmentLimitStore store, IEnumerable<ICatalogEntryHandler<GarnishmentLimit>> handlers, ILogger<CatalogManager<GarnishmentLimit>> logger)
        : base(store, handlers, logger)
    {
        _store = store;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GarnishmentLimit>> ListAsync(CancellationToken cancellationToken = default)
        => [.. await _store.GetAllAsync(cancellationToken)];

    /// <inheritdoc />
    public async Task<GarnishmentLimit> FindForAsync(GarnishmentOrder order, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        return Find(await ListAsync(cancellationToken), order);
    }

    /// <summary>
    /// Finds the limit of an order among some limits.
    /// </summary>
    /// <param name="limits">The limits.</param>
    /// <param name="order">The order.</param>
    /// <returns>The limit, or <see langword="null"/>.</returns>
    public static GarnishmentLimit Find(IEnumerable<GarnishmentLimit> limits, GarnishmentOrder order)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(order);

        return limits
            .Where(limit => limit.Type == order.Type && (order.StartDate == default || limit.AppliesOn(order.StartDate)))
            .MaxBy(limit => limit.FirstDay ?? DateOnly.MinValue);
    }
}
