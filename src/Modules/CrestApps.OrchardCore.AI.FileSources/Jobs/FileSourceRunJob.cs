using CrestApps.Core.AI.FileSources;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.AI.FileSources.Jobs;

/// <summary>
/// Hourly Orchard job that runs every enabled file source whose interval has elapsed.
/// </summary>
/// <remarks>
/// The framework ships a hosted service that does this, but a hosted service registered in a tenant's
/// container is never started, so the schedule is driven from here instead.
/// <para>
/// Which sources are due, and running them, is entirely <see cref="IFileSourceScheduler"/>'s -- the same
/// service the framework's own hosted service calls. This class is the Orchard trigger and nothing else, so
/// a rule about what is due cannot drift between the two hosts.
/// </para>
/// <para>
/// The scheduler creates no scope of its own, which is why this hands it the tenant scope Orchard already
/// opened: everything it reads and writes belongs to this tenant.
/// </para>
/// </remarks>
public sealed class FileSourceRunJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "FileSourceRun";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(10);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<FileSourceRunJob>("File source ingestion");
        job.Description = LocalizationSource.Create<FileSourceRunJob>("Hourly evaluation of file sources; reads and ingests each source that is due.");
        job.Schedule = "0 * * * *";
    }

    /// <inheritdoc/>
    protected override Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(serviceProvider);

        return RunDueSourcesAsync(run, serviceProvider, cancellationToken);
    }

    private static async Task RunDueSourcesAsync(MeasuredTaskRun run, IServiceProvider serviceProvider, CancellationToken cancellationToken)
    {
        // Absent when the feature's services are not in this tenant's container, which is not an error.
        var scheduler = serviceProvider.GetService<IFileSourceScheduler>();

        if (scheduler is null)
        {
            run.Skip();

            return;
        }

        var result = await scheduler.RunDueAsync(cancellationToken);

        // A pass with nothing due is healthy; it shows as a skipped run rather than as nothing at all.
        run.AddItems(result.Ran, "ran");
        run.AddItems(result.Failed, "failed");

        if (result.Failed > 0)
        {
            run.ReportError();
        }

        if (result.Ran == 0 && result.Failed == 0)
        {
            run.Skip();

            return;
        }

        var logger = serviceProvider.GetRequiredService<ILogger<FileSourceRunJob>>();

        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation(
                "Considered {Considered} file source(s): ran {Ran}, failed {Failed}.",
                result.Considered,
                result.Ran,
                result.Failed);
        }
    }
}
