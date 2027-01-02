using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;

namespace CrestApps.OrchardCore.Tickets.Recurring;

/// <summary>
/// Opens the tickets of the recurring schedules' due occurrences.
/// </summary>
[BackgroundTask(
    Title = "Open recurring tickets",
    Schedule = "*/5 * * * *",
    Description = "Opens a ticket from its template for each due occurrence of the recurring ticket schedules, once per occurrence.",
    LockTimeout = 1_000,
    LockExpiration = 900_000)]
public sealed class RecurringTicketsBackgroundTask : IBackgroundTask
{
    /// <inheritdoc/>
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => this.RunAsync(async run =>
        {
            var occurrences = await serviceProvider.GetRequiredService<IRecurringTicketService>().RunDueAsync(cancellationToken: cancellationToken);

            run.AddItems(occurrences.Count(occurrence => occurrence.TicketId is not null), "opened");
            run.AddItems(occurrences.Count(occurrence => occurrence.Skipped), "skipped");
        });
}
