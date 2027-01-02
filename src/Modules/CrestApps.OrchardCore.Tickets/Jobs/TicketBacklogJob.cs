using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Tickets.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Tickets.Jobs;

/// <summary>
/// Takes the daily backlog snapshot of each desk. It runs every hour so a site that was down at midnight still records
/// the day; each desk's day is taken once.
/// </summary>
public sealed class TicketBacklogJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "TicketBacklog";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(10);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<TicketBacklogJob>("Record the ticket backlog");
        job.Description = LocalizationSource.Create<TicketBacklogJob>("Records each desk's open tickets once a day, so the backlog can be reported for past days.");
        job.Schedule = "5 * * * *";
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        run.AddItems(await serviceProvider.GetRequiredService<TicketBacklogRecorder>().RecordAsync(cancellationToken), "desks recorded");
    }
}
