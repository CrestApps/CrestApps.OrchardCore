using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Orders.Jobs;

/// <summary>
/// Every 15 minutes, emails buyers who left a checkout without paying, when Settings › Commerce › Orders asks for it.
/// </summary>
public sealed class CheckoutRecoveryJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "CheckoutRecovery";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(10);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<CheckoutRecoveryJob>("Checkout recovery emails");
        job.Description = LocalizationSource.Create<CheckoutRecoveryJob>("Emails buyers who left a checkout without paying, once, with a link back to what they chose.");
        job.Schedule = "*/15 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var logger = serviceProvider.GetRequiredService<ILogger<CheckoutRecoveryJob>>();
        var sent = 0;

        foreach (var orderId in await serviceProvider.GetRequiredService<CheckoutRecoveryService>().ListCandidatesAsync(cancellationToken))
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            try
            {
                var wasSent = false;

                await ScopedWork.RunAsync(serviceProvider, async services =>
                    wasSent = await services.GetRequiredService<CheckoutRecoveryService>().SendAsync(orderId, cancellationToken));

                if (wasSent)
                {
                    // Saved before the next email goes out, and again when something else saved the order in the meantime:
                    // an email that isn't recorded is sent again by the next run.
                    await ScopedWork.RunUntilSavedAsync(serviceProvider, services =>
                        services.GetRequiredService<CheckoutRecoveryService>().RecordSentAsync(orderId));

                    sent++;
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // One order's problem must not keep the others from being emailed.
                logger.LogError(exception, "The recovery email of order '{OrderId}' couldn't be sent.", orderId);
                run.ReportError(exception);
            }
        }

        run.AddItems(sent, "sent");
    }
}
