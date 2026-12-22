using CrestApps.OrchardCore.Banking.BankDebits.Core.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;

namespace CrestApps.OrchardCore.Banking.BankDebits.Services;

/// <summary>
/// Tells the observers of changes that could not be told at the time, so an invoice never keeps the wrong state.
/// </summary>
[BackgroundTask(
    Title = "Bank debit follow-ups",
    Schedule = "* * * * *",
    Description = "Tells the modules concerned that a bank debit changed, when that failed at the time.",
    LockTimeout = 1_000,
    LockExpiration = 600_000)]
internal sealed class BankDebitWorkBackgroundTask : IBackgroundTask
{
    /// <inheritdoc />
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => this.RunAsync(async run =>
        {
            var (done, failed) = await serviceProvider.GetRequiredService<LeasedWorkRunner<BankDebitWork>>().RunDueAsync(cancellationToken);

            run.AddItems(done, "done");
            run.AddItems(failed, "failed");

            if (done + failed == 0)
            {
                run.Skip();
            }
        });
}
