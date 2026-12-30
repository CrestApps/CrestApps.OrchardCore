using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Memberships.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Memberships.Jobs;

/// <summary>
/// Every hour: ends the memberships whose end date passed, taking their members out of the roles, and reminds the buyers
/// of memberships about to end to renew them.
/// </summary>
public sealed class MembershipsJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "Memberships";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(5);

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
        job.Title = LocalizationSource.Create<MembershipsJob>("Membership end dates");
        job.Description = LocalizationSource.Create<MembershipsJob>("Ends memberships whose end date passed, and takes their members out of the roles. Reminds buyers to renew memberships about to end.");
        job.Schedule = "15 * * * *";
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var memberships = serviceProvider.GetRequiredService<MembershipService>();
        var ended = await memberships.ExpireAsync(200, cancellationToken);
        var reminded = await memberships.RemindAsync(200, cancellationToken);

        run.AddItems(ended, "ended");
        run.AddItems(reminded, "reminded");
    }
}
