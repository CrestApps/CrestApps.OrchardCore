using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Tickets.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Tickets.Jobs;

/// <summary>
/// Closes solved tickets once their desk's auto-close delay has passed.
/// </summary>
public sealed class TicketAutoCloseJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "TicketAutoClose";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(10);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<TicketAutoCloseJob>("Close solved tickets");
        job.Description = LocalizationSource.Create<TicketAutoCloseJob>("Closes solved tickets once their desk's auto-close delay has passed since they were solved.");
        job.Schedule = "*/15 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        run.AddItems(await serviceProvider.GetRequiredService<TicketAutoCloser>().CloseDueAsync(cancellationToken: cancellationToken), "closed");

        // Then the protected information of tickets closed longer ago than their desk keeps it.
        run.AddItems(await serviceProvider.GetRequiredService<TicketProtectedInformationCleaner>().DeleteDueAsync(cancellationToken), "protected information deleted");
    }
}
