using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.YesSql.Core.Migrations;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.Logging;
using YesSql;

namespace CrestApps.OrchardCore.Inventory.Migrations;

/// <summary>
/// Saves the purchase orders made before <see cref="PurchaseOrderLineIndex"/> again, so they too are found by what is on them
/// and the stock they still bring is counted.
/// </summary>
/// <remarks>
/// It starts with the upgrade and goes on in the background from where it got to, until none is left. Nothing of an order
/// changes, so running it again is harmless.
/// </remarks>
internal sealed class PurchaseOrderLinesStep : IResumableStep
{
    /// <summary>
    /// The step's name.
    /// </summary>
    internal const string StepName = "Inventory.PurchaseOrderLines";

    private readonly ISession _session;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="PurchaseOrderLinesStep"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    /// <param name="logger">The logger.</param>
    public PurchaseOrderLinesStep(
        ISession session,
        ILogger<PurchaseOrderLinesStep> logger)
    {
        _session = session;
        _logger = logger;
    }

    /// <inheritdoc/>
    public string Name => StepName;

    /// <inheritdoc/>
    public Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default)
        => CatalogIndexBackfill.RunBatchAsync<PurchaseOrder, PurchaseOrderIndex>(
            _session,
            InventoryConstants.CollectionName,
            context,
            _ => true,
            _logger,
            cancellationToken: cancellationToken);
}
