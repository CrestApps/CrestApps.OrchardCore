using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Classifieds.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Classifieds.Jobs;

/// <summary>
/// Every five minutes: takes down listings whose term ran out, and tells their posters.
/// </summary>
public sealed class ClassifiedsJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "Classifieds";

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
        job.Title = LocalizationSource.Create<ClassifiedsJob>("Listing terms");
        job.Description = LocalizationSource.Create<ClassifiedsJob>("Takes down posted listings whose term ran out, and emails their posters to renew them.");
        job.Schedule = "*/5 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var logger = serviceProvider.GetRequiredService<ILogger<ClassifiedsJob>>();
        var expired = 0;

        foreach (var id in await serviceProvider.GetRequiredService<ClassifiedService>().ListExpiredAsync(200, cancellationToken))
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            try
            {
                var wasExpired = false;

                // Saved before its poster is told, so a listing that can't be saved never has them told again and again.
                await ScopedWork.RunAsync(serviceProvider, async services =>
                    wasExpired = await services.GetRequiredService<ClassifiedService>().ExpireAsync(id));

                if (wasExpired)
                {
                    expired++;
                    await ScopedWork.RunAsync(serviceProvider, services =>
                        services.GetRequiredService<ClassifiedService>().NotifyExpiredAsync(id));
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // One listing's problem must not keep the others up.
                logger.LogError(exception, "The listing '{ContentItemId}' couldn't be taken down, or its poster couldn't be told.", id);
                run.ReportError(exception);
            }
        }

        run.AddItems(expired, "expired");
    }
}
