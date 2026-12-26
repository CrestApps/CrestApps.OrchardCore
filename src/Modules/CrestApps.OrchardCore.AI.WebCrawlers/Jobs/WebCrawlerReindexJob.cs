using CrestApps.Core.AI.WebCrawlers;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.AI.WebCrawlers.Jobs;

/// <summary>
/// Hourly Orchard job that re-crawls every enabled web crawler that is due per its
/// configured re-index interval, indexing only the pages that were added, changed, or removed.
/// </summary>
public sealed class WebCrawlerReindexJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "WebCrawlerReindex";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(10);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<WebCrawlerReindexJob>("Web crawler re-index");
        job.Description = LocalizationSource.Create<WebCrawlerReindexJob>("Hourly evaluation of web crawlers; re-crawls and re-indexes each crawler that is due.");
        job.Schedule = "0 * * * *";
    }

    /// <inheritdoc/>
    protected override Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
        => DoWorkCoreAsync(run, serviceProvider, cancellationToken);

    private static async Task DoWorkCoreAsync(MeasuredTaskRun run, IServiceProvider serviceProvider, CancellationToken cancellationToken)
    {
        var reindexService = serviceProvider.GetService<IWebCrawlerReindexService>();

        if (reindexService is null)
        {
            run.Skip();

            return;
        }

        var logger = serviceProvider.GetRequiredService<ILogger<WebCrawlerReindexJob>>();

        try
        {
            await reindexService.ReindexDueAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "An error occurred while re-indexing due web crawlers.");

            run.ReportError(ex);
        }
    }
}
