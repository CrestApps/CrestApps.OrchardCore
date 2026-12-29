using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.ContactCenter.SharedSkills;

/// <summary>
/// Writes the proficiencies of agents that didn't reach the users' shared skills: the ones saved before Skills was turned
/// on, or while the Agents feature was off, and the ones whose sync failed.
/// </summary>
/// <remarks>
/// It never turns itself off, because such an agent can turn up at any time.
/// </remarks>
internal sealed class SharedAgentSkillsBackfillJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "SharedAgentSkillsBackfill";

    private const int BatchSize = 100;

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(10);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<SharedAgentSkillsBackfillJob>("Contact center shared skills backfill");
        job.Description = LocalizationSource.Create<SharedAgentSkillsBackfillJob>("Copies the proficiencies of agents that did not reach the shared catalog to the users' skills there.");
        job.Schedule = "6-59/15 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var pushed = await serviceProvider.GetRequiredService<SharedAgentSkillsBackfill>().RunAsync(BatchSize, run.ReportError, cancellationToken);

        run.AddItems(pushed, "pushed");
    }
}
