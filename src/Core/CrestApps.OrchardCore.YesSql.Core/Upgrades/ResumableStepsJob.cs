using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.YesSql.Core.Upgrades;

/// <summary>
/// Runs a batch of each pending resumable step every minute. It turns its own schedule off when none is pending, and the
/// next request turns it on again.
/// </summary>
public sealed class ResumableStepsJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "ResumableSteps";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(15);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<ResumableStepsJob>("Resumable upgrade steps");
        job.Description = LocalizationSource.Create<ResumableStepsJob>("Runs upgrade and change work too large for a request, a batch at a time, until it is done. It turns itself off when nothing is left, and on again when there is new work.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var steps = serviceProvider.GetRequiredService<ResumableSteps>();

        var ran = await steps.RunPendingInScopesAsync(
            serviceProvider.GetServices<IResumableStep>().Select(step => step.Name),
            serviceProvider.GetRequiredService<ILogger<ResumableStepsJob>>(),
            cancellationToken);

        run.AddItems(ran, "steps");

        await steps.PauseWhenIdleAsync();
    }
}
