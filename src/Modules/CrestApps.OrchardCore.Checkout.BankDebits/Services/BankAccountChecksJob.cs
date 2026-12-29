using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Checkout.BankDebits.Services;

/// <summary>
/// Brings payment methods in line with their bank accounts, which can have changed while this feature was off, and tells staff
/// about debits that wait for a check nobody finishes.
/// </summary>
internal sealed class BankAccountChecksJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "BankAccountChecks";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(10);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<BankAccountChecksJob>("Bank account checks");
        job.Description = LocalizationSource.Create<BankAccountChecksJob>("Updates the payment methods of bank accounts that changed while the feature was off, and records a payment issue for each debit that waits a week for the check of its bank account.");
        job.Schedule = "17 * * * *";
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var checks = serviceProvider.GetRequiredService<BankAccountChecks>();
        var logger = serviceProvider.GetRequiredService<ILogger<BankAccountChecksJob>>();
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
                run.ReportError(exception);
            }
        }

        var reported = await checks.ReportWaitingAsync(cancellationToken);

        run.AddItems(updated, "updated");
        run.AddItems(reported, "reported");

        if (updated + reported == 0)
        {
            run.Skip();
        }
    }
}
