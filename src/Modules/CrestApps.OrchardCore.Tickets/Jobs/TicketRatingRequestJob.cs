using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Tickets.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Tickets.Jobs;

/// <summary>
/// Asks requesters to rate their solved tickets once their desk's delay has passed.
/// </summary>
public sealed class TicketRatingRequestJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "TicketRatingRequest";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(10);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<TicketRatingRequestJob>("Ask requesters to rate solved tickets");
        job.Description = LocalizationSource.Create<TicketRatingRequestJob>("E-mails the requester of a solved ticket a link to rate it, once, when the desk's rating delay has passed.");
        job.Schedule = "20 * * * *";
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        run.AddItems(await serviceProvider.GetRequiredService<TicketRatingRequests>().SendDueAsync(cancellationToken), "asked");
    }
}
