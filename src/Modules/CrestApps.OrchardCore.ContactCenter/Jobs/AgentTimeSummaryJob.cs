using CrestApps.OrchardCore.ContactCenter.Reports.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.ContactCenter.Jobs;

/// <summary>
/// Keeps the daily agent time summaries the time-based workforce reports read up to date. The job lock is
/// what makes the roller single-writer across nodes.
/// </summary>
public sealed class AgentTimeSummaryJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "AgentTimeSummary";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(5);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<AgentTimeSummaryJob>("Contact center agent time summaries");
        job.Description = LocalizationSource.Create<AgentTimeSummaryJob>("Summarizes each finished day of agent state changes for the workforce reports, and backfills earlier days.");
        job.Schedule = "*/5 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var roller = serviceProvider.GetRequiredService<AgentTimeSummaryRoller>();
        var logger = serviceProvider.GetRequiredService<ILogger<AgentTimeSummaryJob>>();

        try
        {
            await roller.RollAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            run.ReportError(ex);
            logger.LogError(ex, "An error occurred while updating the Contact Center agent time summaries.");
        }
    }
}
