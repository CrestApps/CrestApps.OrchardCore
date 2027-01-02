using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Tickets.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;

namespace CrestApps.OrchardCore.Tickets.Email.BackgroundTasks;

/// <summary>
/// Sends the automatic requester e-mails a ticket's address held back while it was paused or at its limit.
/// </summary>
[BackgroundTask(
    Title = "Send held ticket e-mails",
    Schedule = "*/5 * * * *",
    Description = "Sends the automatic requester e-mails (received, solved, rate your ticket) their address held back, once it may send again.",
    LockTimeout = 1_000,
    LockExpiration = 600_000)]
public sealed class HeldTicketEmailBackgroundTask : IBackgroundTask
{
    /// <inheritdoc/>
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => this.RunAsync(async run => run.AddItems(await serviceProvider.GetRequiredService<TicketEmailOutbox>().SendHeldAsync(cancellationToken), "sent"));
}
