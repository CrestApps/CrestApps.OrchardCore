using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Services;

/// <summary>
/// Every hour: ends authorizations past their last day and closes those nobody signed.
/// </summary>
[BackgroundTask(
    Title = "Payment authorization upkeep",
    Schedule = "23 * * * *",
    Description = "Ends the payment authorizations that are past their last day, and closes the requests that nobody signed 30 days after their link expired.",
    LockTimeout = 1_000,
    LockExpiration = 1_800_000)]
internal sealed class PaymentAuthorizationMaintenanceBackgroundTask : IBackgroundTask
{
    /// <inheritdoc/>
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => this.RunAsync(async run =>
        {
            var changed = await serviceProvider.GetRequiredService<PaymentAuthorizationMaintenance>().RunAsync(cancellationToken);

            run.AddItems(changed, "changed");

            if (changed == 0)
            {
                run.Skip();
            }
        });
}
