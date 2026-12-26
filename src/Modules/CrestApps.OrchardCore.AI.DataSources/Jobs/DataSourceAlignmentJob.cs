using CrestApps.Core.AI.DataSources;
using CrestApps.Core.AI.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.AI.DataSources.Jobs;

/// <summary>
/// Represents the data source alignment job.
/// </summary>
public sealed class DataSourceAlignmentJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "DataSourceAlignment";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(10);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<DataSourceAlignmentJob>("AI data source alignment");
        job.Description = LocalizationSource.Create<DataSourceAlignmentJob>("Daily alignment of AI knowledge-base indexes with their mapped data sources.");
        job.Schedule = "0 2 * * *";
    }

    /// <inheritdoc/>
    protected override Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
        => DoWorkCoreAsync(run, serviceProvider, cancellationToken);

    private static async Task DoWorkCoreAsync(MeasuredTaskRun run, IServiceProvider serviceProvider, CancellationToken cancellationToken)
    {
        var logger = serviceProvider.GetRequiredService<ILogger<DataSourceAlignmentJob>>();
        var dataSourceStore = serviceProvider.GetService<IAIDataSourceStore>();

        if (dataSourceStore is null)
        {
            run.Skip();

            return;
        }

        var dataSources = (await dataSourceStore.GetAllAsync(cancellationToken)).ToArray();

        if (dataSources.Length == 0)
        {
            run.Skip();

            return;
        }

        try
        {
            var indexingService = serviceProvider.GetRequiredService<IAIDataSourceIndexingService>();

            await indexingService.SyncAllAsync(cancellationToken);

            // Each data source's sync is measured on crestapps.ai.datasource.sync.duration.
            run.AddItems(dataSources.Length, "considered");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error during AI data-source alignment job.");

            run.ReportError(ex);
        }
    }
}
