using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Indexes;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.YesSql.Core.Migrations;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.Logging;
using YesSql;

namespace CrestApps.OrchardCore.Orders.Migrations;

/// <summary>
/// Saves the orders made before <see cref="OrderSearchIndex"/> again, so they too are found by their customer's name and by
/// what is on them.
/// </summary>
/// <remarks>
/// It runs in the background, some orders a minute from where the last run got to, until none is left. Nothing of an order
/// changes, so running it again is harmless.
/// </remarks>
internal sealed class OrderSearchStep : IResumableStep
{
    /// <summary>
    /// The step's name.
    /// </summary>
    internal const string StepName = "Orders.Search";

    private readonly ISession _session;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="OrderSearchStep"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    /// <param name="logger">The logger.</param>
    public OrderSearchStep(
        ISession session,
        ILogger<OrderSearchStep> logger)
    {
        _session = session;
        _logger = logger;
    }

    /// <inheritdoc/>
    public string Name => StepName;

    /// <inheritdoc/>
    public Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default)
        => CatalogIndexBackfill.RunBatchAsync<Order, OrderIndex>(
            _session,
            OrderConstants.CollectionName,
            context,
            _ => true,
            _logger,
            cancellationToken: cancellationToken);
}
