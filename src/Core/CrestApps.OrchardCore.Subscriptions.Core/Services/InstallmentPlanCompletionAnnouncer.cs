using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// Tells what a completed installment plan pays for (an order paid later) that the plan is paid off, through the
/// <see cref="IInstallmentPlanEventHandler"/> implementations.
/// </summary>
/// <remarks>
/// The plan is saved as <see cref="InstallmentPlanStatus.Completed"/> with
/// <see cref="InstallmentPlan.CompletionAnnouncementPending"/> set, in the unit of work that completed it, so what
/// completed it (a settlement, a saved card's charge) is committed whatever the handlers do. The handlers then run in a
/// child scope with a unit of work of their own, which also clears the mark: what they change and the mark are committed
/// together, and a handler that fails leaves nothing behind but the mark, which the schedule sweep finds and announces
/// again. The caller's unit of work is never canceled or committed here.
/// </remarks>
public sealed class InstallmentPlanCompletionAnnouncer
{
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="InstallmentPlanCompletionAnnouncer"/> class.
    /// </summary>
    /// <param name="serviceScopeFactory">Makes the scope the handlers run in outside a shell (tools and tests).</param>
    /// <param name="logger">The logger.</param>
    public InstallmentPlanCompletionAnnouncer(IServiceScopeFactory serviceScopeFactory, ILogger<InstallmentPlanCompletionAnnouncer> logger)
    {
        _serviceScopeFactory = serviceScopeFactory;
        _logger = logger;
    }

    /// <summary>
    /// Announces the plan's completion when it is complete and not announced yet. It never throws: a failure is logged,
    /// and the plan stays marked for the next sweep.
    /// </summary>
    /// <param name="planId">The plan, saved as complete already.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the plan's completion is announced now.</returns>
    public async Task<bool> AnnounceAsync(string planId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(planId);

        var announced = false;

        try
        {
            if (ShellScope.Current is not null)
            {
                await ShellScope.UsingChildScopeAsync(async scope => announced = await AnnounceInScopeAsync(scope.ServiceProvider, planId, cancellationToken));
            }
            else
            {
                await using var scope = _serviceScopeFactory.CreateAsyncScope();

                announced = await AnnounceInScopeAsync(scope.ServiceProvider, planId, cancellationToken);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "The completion of installment plan '{PlanId}' could not be announced; the schedule sweep announces it again.", planId);
        }

        return announced;
    }

    private static async Task<bool> AnnounceInScopeAsync(IServiceProvider services, string planId, CancellationToken cancellationToken)
    {
        var plans = services.GetRequiredService<IInstallmentPlanStore>();
        var session = services.GetRequiredService<ISession>();

        if (await plans.FindByIdAsync(planId, cancellationToken) is not { Status: InstallmentPlanStatus.Completed, CompletionAnnouncementPending: true } plan)
        {
            return false;
        }

        try
        {
            foreach (var handler in services.GetServices<IInstallmentPlanEventHandler>())
            {
                await handler.CompletedAsync(new InstallmentPlanCompletedContext(plan), cancellationToken);
            }
        }
        catch
        {
            // Only this scope's own unit of work is canceled: what the handlers wrote before one failed is not kept.
            await session.CancelAsync();

            throw;
        }

        plan.CompletionAnnouncementPending = false;

        await plans.UpdateAsync(plan, cancellationToken);
        await session.SaveChangesAsync(cancellationToken);

        return true;
    }
}
