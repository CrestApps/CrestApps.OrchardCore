using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;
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
/// together. The caller's unit of work is never canceled or committed here.
/// <para>
/// A handler that fails leaves nothing of that unit of work behind. The failure is counted on the plan in another unit of
/// work of its own, and the plan is not tried again before <see cref="InstallmentPlan.NextCompletionAnnouncementUtc"/>,
/// which doubles from <see cref="FirstRetryDelay"/> up to <see cref="MaximumRetryDelay"/>: what the handlers do outside a
/// unit of work (workflows, e-mails, the deferred tasks Orchard Core runs when a scope ends, even a failed one) would
/// otherwise repeat on every sweep. After <see cref="MaximumAttempts"/> failures the plan stops being tried, and a
/// <see cref="PaymentIssueKinds.CompletionNotAnnounced"/> payment issue tells staff to release what it paid for by hand.
/// </para>
/// </remarks>
public sealed class InstallmentPlanCompletionAnnouncer
{
    /// <summary>
    /// How many times a plan's completion is tried before staff are asked to finish it by hand.
    /// </summary>
    public const int MaximumAttempts = 10;

    /// <summary>
    /// How long after the first failure the completion is tried again; each later failure doubles it.
    /// </summary>
    public static readonly TimeSpan FirstRetryDelay = TimeSpan.FromMinutes(15);

    /// <summary>
    /// The longest wait between two tries.
    /// </summary>
    public static readonly TimeSpan MaximumRetryDelay = TimeSpan.FromDays(1);

    private const int MaximumErrorLength = 500;

    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="InstallmentPlanCompletionAnnouncer"/> class.
    /// </summary>
    /// <param name="serviceScopeFactory">Makes the scopes the handlers run in outside a shell (tools and tests).</param>
    /// <param name="clock">The clock the retries are timed by.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public InstallmentPlanCompletionAnnouncer(IServiceScopeFactory serviceScopeFactory, IClock clock, ILogger<InstallmentPlanCompletionAnnouncer> logger, IStringLocalizer<InstallmentPlanCompletionAnnouncer> stringLocalizer)
    {
        _serviceScopeFactory = serviceScopeFactory;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <summary>
    /// Announces the plan's completion when it is complete, not announced yet, and due to be tried. It never throws: a
    /// failure is logged and counted on the plan, which stays marked for a later sweep until it runs out of tries.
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
            await InChildScopeAsync(async services => announced = await AnnounceInScopeAsync(services, planId, cancellationToken));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "The completion of installment plan '{PlanId}' could not be announced.", planId);

            await RecordFailureAsync(planId, exception, cancellationToken);
        }

        return announced;
    }

    // In a child of the current shell scope, as in production, or a new service scope outside a shell.
    private async Task InChildScopeAsync(Func<IServiceProvider, Task> work)
    {
        if (ShellScope.Current is not null)
        {
            await ShellScope.UsingChildScopeAsync(scope => work(scope.ServiceProvider));

            return;
        }

        await using var scope = _serviceScopeFactory.CreateAsyncScope();

        await work(scope.ServiceProvider);
    }

    private async Task<bool> AnnounceInScopeAsync(IServiceProvider services, string planId, CancellationToken cancellationToken)
    {
        var plans = services.GetRequiredService<IInstallmentPlanStore>();
        var session = services.GetRequiredService<ISession>();

        if (await plans.FindByIdAsync(planId, cancellationToken) is not { Status: InstallmentPlanStatus.Completed, CompletionAnnouncementPending: true } plan ||
            plan.NextCompletionAnnouncementUtc > _clock.UtcNow)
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
        plan.NextCompletionAnnouncementUtc = null;

        await plans.UpdateAsync(plan, cancellationToken);
        await session.SaveChangesAsync(cancellationToken);

        return true;
    }

    // Counts the failure in a unit of work of its own, and stops trying once the plan runs out of tries.
    private async Task RecordFailureAsync(string planId, Exception exception, CancellationToken cancellationToken)
    {
        try
        {
            await InChildScopeAsync(async services =>
            {
                var plans = services.GetRequiredService<IInstallmentPlanStore>();

                if (await plans.FindByIdAsync(planId, cancellationToken) is not { CompletionAnnouncementPending: true } plan)
                {
                    return;
                }

                plan.CompletionAnnouncementAttempts++;
                plan.CompletionAnnouncementError = exception.Message is { Length: > MaximumErrorLength } message ? message[..MaximumErrorLength] : exception.Message;

                if (plan.CompletionAnnouncementAttempts >= MaximumAttempts)
                {
                    plan.CompletionAnnouncementPending = false;
                    plan.NextCompletionAnnouncementUtc = null;

                    await RecordGivenUpAsync(services, plan, cancellationToken);
                }
                else
                {
                    plan.NextCompletionAnnouncementUtc = _clock.UtcNow + GetRetryDelay(plan.CompletionAnnouncementAttempts);
                }

                await plans.UpdateAsync(plan, cancellationToken);
                await services.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);
            });
        }
        catch (Exception recordException) when (recordException is not OperationCanceledException)
        {
            _logger.LogError(recordException, "The failed completion of installment plan '{PlanId}' could not be recorded; the schedule sweep tries it again.", planId);
        }
    }

    private async Task RecordGivenUpAsync(IServiceProvider services, InstallmentPlan plan, CancellationToken cancellationToken)
    {
        _logger.LogWarning("The completion of installment plan '{PlanId}' failed {Attempts} times and is no longer tried: {Error}", plan.ItemId, plan.CompletionAnnouncementAttempts, plan.CompletionAnnouncementError);

        if (services.GetService<IPaymentIssueRecorder>() is { } issues)
        {
            await issues.RecordAsync(new PaymentIssue
            {
                Kind = PaymentIssueKinds.CompletionNotAnnounced,
                Message = S["Installment plan '{0}' was paid in full, but what it paid for ({1} {2}) could not be told after {3} tries, so it was stopped. Release it by hand, such as by delivering the order's downloads and memberships.", plan.Title, plan.ReferenceType, plan.ReferenceId, plan.CompletionAnnouncementAttempts],
                Error = plan.CompletionAnnouncementError,
                ReferenceType = SubscriptionConstants.InstallmentPlans.ReferenceType,
                ReferenceId = plan.ItemId,
                Amount = plan.TotalAmount,
                Currency = plan.Currency,
            }, cancellationToken);
        }
    }

    // 15 minutes, 30 minutes, an hour, and so on, never more than a day.
    internal static TimeSpan GetRetryDelay(int failures)
    {
        var delay = FirstRetryDelay * Math.Pow(2, Math.Clamp(failures - 1, 0, 20));

        return delay < MaximumRetryDelay ? delay : MaximumRetryDelay;
    }
}
