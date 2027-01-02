using CrestApps.OrchardCore.WorkOrders.Models;
using CrestApps.OrchardCore.WorkOrders.Services;
using Microsoft.Extensions.Logging;
using YesSql;

namespace CrestApps.OrchardCore.WorkOrders.Core.Services;

/// <summary>
/// Bills a work order that was just completed. Billing makes documents of its own, and may commit or cancel the session
/// to do so, so the completion is saved first: the work order stays completed, and is stored once, whatever billing does.
/// </summary>
public sealed class WorkOrderBiller
{
    private readonly ISession _session;
    private readonly IEnumerable<IWorkOrderBilling> _billing;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="WorkOrderBiller"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="billing">The billing services: Invoicing's, and the debt Transactions posts.</param>
    /// <param name="logger">The logger.</param>
    public WorkOrderBiller(ISession session, IEnumerable<IWorkOrderBilling> billing, ILogger<WorkOrderBiller> logger)
    {
        _session = session;
        _billing = billing;
        _logger = logger;
    }

    /// <summary>
    /// Gets a value indicating whether completed work orders are billed.
    /// </summary>
    public bool Bills => _billing.Any();

    /// <summary>
    /// Saves the session, then bills the work order with the billing of the highest priority. Saving detaches what was
    /// loaded, so the caller reads it again before changing it.
    /// </summary>
    /// <param name="workOrder">The completed work order.</param>
    /// <param name="type">Its type.</param>
    /// <param name="amount">The amount billed.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>What was billed, or nothing and <c>Failed</c> when billing threw.</returns>
    public async Task<(WorkOrderBillingResult Billed, bool Failed)> BillAsync(WorkOrder workOrder, WorkOrderType type, decimal amount, CancellationToken cancellationToken = default)
    {
        var billing = _billing.OrderByDescending(billing => billing.Priority).First();

        await _session.SaveChangesAsync(cancellationToken);

        try
        {
            return (await billing.InvoiceAsync(WorkOrderBillingRules.CreateBillingRequest(workOrder, type, amount), cancellationToken), false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "Work order '{WorkOrderId}' was completed, but it couldn't be invoiced.", workOrder.ItemId);

            return (null, true);
        }
    }
}
