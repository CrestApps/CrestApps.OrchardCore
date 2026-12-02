namespace CrestApps.OrchardCore.Subscriptions.Services;

/// <summary>
/// Reacts to the lifecycle of an installment plan. A plan pays for what its <c>ReferenceType</c> and <c>ReferenceId</c>
/// name, and often replaces a balance owed (its <c>SourceTransactionId</c>), such as an order's Pay Later balance the
/// customer chose to pay in installments. The plan's payments name the plan, not that record, so the record's owner learns
/// here that it was paid.
/// </summary>
public interface IInstallmentPlanEventHandler
{
    /// <summary>
    /// Called when every payment of the plan was received or canceled and the plan is marked complete, under the plan's
    /// lock and before the plan is saved: what the handler changes is committed with the plan's completion. When a handler
    /// throws, the unit of work it runs in is canceled, so nothing the run or the other handlers wrote is kept. When a
    /// handler throws, or the commit fails, the plan isn't saved as complete; it completes again on its next run (the
    /// schedule sweep runs every open plan) and the handlers are called again, so a handler must be idempotent.
    /// </summary>
    /// <param name="context">The plan that completed.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task CompletedAsync(InstallmentPlanCompletedContext context, CancellationToken cancellationToken = default);
}
