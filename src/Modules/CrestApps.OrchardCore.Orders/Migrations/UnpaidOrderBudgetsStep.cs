using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Indexes;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.YesSql.Core.Migrations;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.Logging;
using YesSql;

namespace CrestApps.OrchardCore.Orders.Migrations;

/// <summary>
/// Indexes the unpaid orders (drafts and orders awaiting payment) saved before the index kept when an order committed part
/// of its account's budget again. Only those with a hold, or an approval that wasn't rejected, and no date in the index yet are saved; the
/// abandoned order sweep keeps them few. While it is pending, <see cref="OrderQuery.BudgetCommittedOnOrAfter"/> matches the
/// orders without a date too.
/// </summary>
internal sealed class UnpaidOrderBudgetsStep : IResumableStep
{
    /// <summary>
    /// The step's name.
    /// </summary>
    public const string StepName = OrderConstants.UnpaidOrderBudgetsStepName;

    private readonly ISession _session;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="UnpaidOrderBudgetsStep"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    /// <param name="logger">The logger an order that can't be indexed again is logged to.</param>
    public UnpaidOrderBudgetsStep(ISession session, ILogger<UnpaidOrderBudgetsStep> logger)
    {
        _session = session;
        _logger = logger;
    }

    /// <inheritdoc/>
    public string Name => StepName;

    /// <summary>
    /// Gets how many orders one run visits.
    /// </summary>
    internal int BatchSize { get; init; } = CatalogIndexBackfill.DefaultBatchSize;

    /// <inheritdoc/>
    public Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default)
        => CatalogIndexBackfill.RunBatchAsync<Order, OrderIndex>(
            _session,
            OrderConstants.CollectionName,
            context,
            order => order.BudgetHold is not null || order.Approval is { Status: OrderApprovalStatus.Pending or OrderApprovalStatus.Approved },
            _logger,
            index => (index.Status == OrderStatus.Draft || index.Status == OrderStatus.AwaitingPayment) && index.BudgetCommittedUtc == null,
            BatchSize,
            cancellationToken: cancellationToken);
}
