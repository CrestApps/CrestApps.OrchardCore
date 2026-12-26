using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Inventory.Jobs;

/// <summary>
/// Every five minutes, lets go of stock held for orders that weren't paid in time.
/// </summary>
public sealed class ExpiredStockHoldsJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "ExpiredStockHolds";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(5);

    private const int BatchSize = 500;

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<ExpiredStockHoldsJob>("Expired stock holds");
        job.Description = LocalizationSource.Create<ExpiredStockHoldsJob>("Releases stock held for orders that weren't paid before the hold expired.");
        job.Schedule = "*/5 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var logger = serviceProvider.GetRequiredService<ILogger<ExpiredStockHoldsJob>>();

        var released = await serviceProvider.GetRequiredService<IInventoryService>().ReleaseExpiredAsync(BatchSize, cancellationToken);

        if (released == 0)
        {
            run.Skip();

            return;
        }

        run.AddItems(released, "released");

        // A full batch may leave more expired holds for the next run.
        if (released >= BatchSize)
        {
            run.BudgetExceeded();
        }

        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation("Released {Count} expired stock holds.", released);
        }
    }
}
