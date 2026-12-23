using CrestApps.OrchardCore.Banking.BankDebits.Services;
using CrestApps.OrchardCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;

namespace CrestApps.OrchardCore.Banking.BankDebits.Services;

/// <summary>
/// Moves the debits the bank has along with the calendar, and stops those that may no longer be made.
/// </summary>
[BackgroundTask(
    Title = "Bank debit clearing",
    Schedule = "*/5 * * * *",
    Description = "Counts a bank debit as paid once its clearing time is over without a return, and stops debits whose account or authorization ended.",
    LockTimeout = 1_000,
    LockExpiration = 1_800_000)]
internal sealed class BankDebitClearingBackgroundTask : IBackgroundTask
{
    /// <inheritdoc />
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => this.RunAsync(async run =>
        {
            var result = await serviceProvider.GetRequiredService<IBankDebitService>().AdvanceAsync(cancellationToken);

            run.AddItems(result.Settling, "settling");
            run.AddItems(result.Cleared, "cleared");
            run.AddItems(result.Stopped, "stopped");

            if (result.Settling + result.Cleared + result.Stopped == 0)
            {
                run.Skip();
            }
        });
}
