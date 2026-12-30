using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Orders.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Orders.Jobs;

/// <summary>
/// Every 15 minutes, cancels unpaid orders that nothing can pay for any more, so what they hold is let go.
/// </summary>
public sealed class AbandonedOrdersJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "AbandonedOrders";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(10);

    /// <inheritdoc/>
    protected override string LockName => CheckoutJobLocks.PaidOrders;

    /// <inheritdoc/>
    protected override TimeSpan LockTimeout => CheckoutJobLocks.Timeout;

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<AbandonedOrdersJob>("Abandoned orders");
        job.Description = LocalizationSource.Create<AbandonedOrdersJob>("Cancels unpaid orders whose checkout was canceled, failed, expired or never started.");
        job.Schedule = "*/15 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var canceled = await serviceProvider.GetRequiredService<AbandonedOrderSweeper>().SweepAsync(cancellationToken);

        run.AddItems(canceled, "cancelled");
    }
}
