using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Workforce.ContactCenter.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using YesSql;

namespace CrestApps.OrchardCore.Workforce.ContactCenter.Jobs;

/// <summary>
/// Raises an alert for every agent out of adherence long enough, once per episode.
/// </summary>
public sealed class AdherenceAlertsJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "AdherenceAlerts";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(1);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<AdherenceAlertsJob>("Workforce adherence alerts");
        job.Description = LocalizationSource.Create<AdherenceAlertsJob>("Raises the Agent Out Of Adherence event for agents out of adherence longer than their rule allows.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var logger = serviceProvider.GetRequiredService<ILogger<AdherenceAlertsJob>>();

        try
        {
            var raised = await serviceProvider.GetRequiredService<AdherenceService>().RaiseAlertsAsync(cancellationToken);
            await serviceProvider.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);

            run.AddItems(raised, "raised");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            run.ReportError(ex);
            logger.LogError(ex, "An error occurred while raising the adherence alerts.");
        }
    }
}
