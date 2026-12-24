using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Memberships.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;

namespace CrestApps.OrchardCore.Memberships.BackgroundTasks;

/// <summary>
/// Every hour: ends the memberships whose end date passed, taking their members out of the roles, and reminds the buyers
/// of memberships about to end to renew them.
/// </summary>
[BackgroundTask(
    Title = "Membership end dates",
    Schedule = "15 * * * *",
    Description = "Ends memberships whose end date passed, and takes their members out of the roles. Reminds buyers to renew memberships about to end.",
    LockTimeout = 3_000,
    LockExpiration = 300_000)]
public sealed class MembershipsBackgroundTask : IBackgroundTask
{
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
    {
        return this.RunAsync(async run =>
        {
            var memberships = serviceProvider.GetRequiredService<MembershipService>();
            var ended = await memberships.ExpireAsync(200, cancellationToken);
            var reminded = await memberships.RemindAsync(200, cancellationToken);

            run.AddItems(ended, "ended");
            run.AddItems(reminded, "reminded");
        });
    }
}
