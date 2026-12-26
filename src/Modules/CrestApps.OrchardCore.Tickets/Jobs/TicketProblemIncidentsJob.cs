using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Tickets.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Tickets.Jobs;

/// <summary>
/// Solves the open incidents of solved problems that the request solving the problem left, a few hundred a run.
/// </summary>
public sealed class TicketProblemIncidentsJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "TicketProblemIncidents";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(10);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<TicketProblemIncidentsJob>("Solve incidents of solved problems");
        job.Description = LocalizationSource.Create<TicketProblemIncidentsJob>("Solves the open incidents of solved problems beyond the ones solved with the problem.");
        job.Schedule = "*/5 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        run.AddItems(await serviceProvider.GetRequiredService<TicketProblemCascade>().RunAsync(cancellationToken), "solved");
    }
}
