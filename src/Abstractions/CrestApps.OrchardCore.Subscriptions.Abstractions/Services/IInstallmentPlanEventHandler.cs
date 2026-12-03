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
    /// Called once the plan is saved as complete (every payment received or canceled), with
    /// <c>InstallmentPlan.CompletionAnnouncementPending</c> set, under the plan's lock. The handlers run in a child scope
    /// with a unit of work of their own, never the one that completed the plan: what they change is committed with the
    /// mark's clearing. When a handler throws, or that commit fails, that unit of work is canceled, the plan stays marked,
    /// and the schedule sweep calls the handlers again, so a handler must be idempotent.
    /// </summary>
    /// <param name="context">The plan that completed.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task CompletedAsync(InstallmentPlanCompletedContext context, CancellationToken cancellationToken = default);
}
