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
    /// lock and before the plan is saved. It is called once per completion, but a handler must still be idempotent: when
    /// the plan's save fails, the plan completes again later. A handler that throws is logged and doesn't stop the plan.
    /// </summary>
    /// <param name="context">The plan that completed.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task CompletedAsync(InstallmentPlanCompletedContext context, CancellationToken cancellationToken = default);
}
