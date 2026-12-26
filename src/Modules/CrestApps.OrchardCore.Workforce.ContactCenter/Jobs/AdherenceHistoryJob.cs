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
/// Saves each agent's adherence for their previous day once it is over in their time zone.
/// </summary>
public sealed class AdherenceHistoryJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "AdherenceHistory";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(15);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<AdherenceHistoryJob>("Workforce adherence history");
        job.Description = LocalizationSource.Create<AdherenceHistoryJob>("Saves each agent's adherence and conformance for their previous day.");
        job.Schedule = "15 * * * *";
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var logger = serviceProvider.GetRequiredService<ILogger<AdherenceHistoryJob>>();

        try
        {
            var saved = await serviceProvider.GetRequiredService<AdherenceService>().SavePreviousDaysAsync(cancellationToken);
            await serviceProvider.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);

            run.AddItems(saved, "saved");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            run.ReportError(ex);
            logger.LogError(ex, "An error occurred while saving the adherence history.");
        }
    }
}
