using CrestApps.OrchardCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.BackgroundTasks;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.Checkout.BankDebits.Services;

/// <summary>
/// Brings payment methods in line with their bank accounts, which can have changed while this feature was off, and tells staff
/// about debits that wait for a check nobody finishes.
/// </summary>
[BackgroundTask(
    Title = "Bank account checks",
    Schedule = "17 * * * *",
    Description = "Updates the payment methods of bank accounts that changed while the feature was off, and records a payment issue for each debit that waits a week for the check of its bank account.",
    LockTimeout = 1_000,
    LockExpiration = 600_000)]
internal sealed class BankAccountChecksBackgroundTask : IBackgroundTask
{
    /// <inheritdoc />
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => this.RunAsync(async run =>
        {
            var checks = serviceProvider.GetRequiredService<BankAccountChecks>();
            var logger = serviceProvider.GetRequiredService<ILogger<BankAccountChecksBackgroundTask>>();
            var outdated = await checks.ListOutdatedAsync(cancellationToken);
            var updated = 0;

            foreach (var id in outdated)
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    // Each in a scope of its own, which holds the lock of its owner until it is saved.
                    await ShellScope.UsingChildScopeAsync(async scope =>
                    {
                        if (await scope.ServiceProvider.GetRequiredService<BankAccountChecks>().UpdateMethodAsync(id, cancellationToken))
                        {
                            updated++;
                        }
                    });
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    logger.LogError(exception, "The payment method '{PaymentMethodId}' could not be brought in line with its bank account. It is tried again.", id);
                }
            }

            var reported = await checks.ReportWaitingAsync(cancellationToken);

            run.AddItems(updated, "updated");
            run.AddItems(reported, "reported");

            if (updated + reported == 0)
            {
                run.Skip();
            }
        });
}
