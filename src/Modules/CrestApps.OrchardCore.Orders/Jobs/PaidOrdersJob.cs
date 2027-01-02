using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Orders.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Orders.Jobs;

/// <summary>
/// Every 15 minutes, delivers what an order paid later held back when its balances are all paid and the look at it after the
/// last payment was lost, such as when the site restarted at that moment.
/// </summary>
public sealed class PaidOrdersJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "PaidOrdersNotDelivered";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => CheckoutJobLocks.Expiration;

    /// <inheritdoc/>
    protected override string LockName => CheckoutJobLocks.PaidOrders;

    /// <inheritdoc/>
    protected override bool TakesTurns => true;

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<PaidOrdersJob>("Paid orders not delivered");
        job.Description = LocalizationSource.Create<PaidOrdersJob>("Delivers what an order paid later held back, when it was paid and its delivery was missed.");
        job.Schedule = "*/15 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var released = await serviceProvider.GetRequiredService<OrderSettlementSweeper>().SweepAsync(cancellationToken);

        run.AddItems(released, "released");
    }
}
