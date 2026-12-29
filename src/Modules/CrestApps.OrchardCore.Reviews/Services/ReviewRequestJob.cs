using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Reviews.Services;

/// <summary>
/// Once an hour, emails the review requests that are due.
/// </summary>
public sealed class ReviewRequestJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "ReviewRequest";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(15);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<ReviewRequestJob>("Review requests");
        job.Description = LocalizationSource.Create<ReviewRequestJob>("Asks buyers who accept marketing to review what they bought, some days after paying.");
        job.Schedule = "15 * * * *";
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var logger = serviceProvider.GetRequiredService<ILogger<ReviewRequestJob>>();
        var sent = 0;

        foreach (var orderId in await serviceProvider.GetRequiredService<ReviewRequestService>().ListDueAsync(cancellationToken))
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            try
            {
                var wasSent = false;

                await ScopedWork.RunAsync(serviceProvider, async services =>
                    wasSent = await services.GetRequiredService<ReviewRequestService>().SendAsync(orderId, cancellationToken));

                // Asked once either way: a buyer who doesn't accept marketing isn't asked later. It is saved before the next
                // email goes out, and again when something else saved the order in the meantime.
                await ScopedWork.RunUntilSavedAsync(serviceProvider, services =>
                    services.GetRequiredService<ReviewRequestService>().RecordAskedAsync(orderId));

                if (wasSent)
                {
                    sent++;
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // One order's problem must not keep the others from being emailed.
                logger.LogError(exception, "The review request of order '{OrderId}' couldn't be sent.", orderId);
                run.ReportError(exception);
            }
        }

        run.AddItems(sent, "sent");
    }
}
