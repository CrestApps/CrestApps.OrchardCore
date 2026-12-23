using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.FollowUps.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;

namespace CrestApps.OrchardCore.FollowUps.Services;

/// <summary>
/// Every minute: sends the follow-up steps that are due and inside their send window.
/// </summary>
[BackgroundTask(
    Title = "Follow-ups",
    Schedule = "* * * * *",
    Description = "Sends the follow-up steps that are due, once each, inside their send window.",
    LockTimeout = 3_000,
    LockExpiration = 600_000)]
internal sealed class FollowUpBackgroundTask : IBackgroundTask
{
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => this.RunAsync(async run =>
        {
            var count = await serviceProvider.GetRequiredService<FollowUpProcessor>().RunDueAsync(cancellationToken);

            if (count == 0)
            {
                run.Skip();
            }

            run.AddItems(count);
        });
}
