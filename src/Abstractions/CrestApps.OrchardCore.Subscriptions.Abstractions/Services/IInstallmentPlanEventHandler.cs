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
    /// Called once, when every payment of the plan was received or canceled and the plan was marked complete and saved,
    /// still under the plan's lock. A handler that throws is logged and doesn't undo the plan's completion; the
    /// handler's changes are saved with the rest of the unit of work it runs in.
    /// </summary>
    /// <param name="context">The plan that completed.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task CompletedAsync(InstallmentPlanCompletedContext context, CancellationToken cancellationToken = default);
}
