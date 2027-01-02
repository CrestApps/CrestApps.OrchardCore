using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;

namespace CrestApps.OrchardCore.Learning.Moodle.Services;

/// <summary>
/// Goes on with the run that is open, and deletes extracted backups nothing reads any more.
/// </summary>
[BackgroundTask(
    Title = "Move from Moodle",
    Schedule = "*/5 * * * *",
    Description = "Goes on with the move from Moodle that is open.",
    LockTimeout = 1_000,
    LockExpiration = 1_200_000)]
internal sealed class MoodleMoveBackgroundTask : IBackgroundTask
{
    /// <inheritdoc />
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => this.RunAsync(async run =>
        {
            var (done, turns) = await serviceProvider.GetRequiredService<LeasedWorkRunner<MoodleRun>>().RunDueAsync(cancellationToken);

            run.AddItems(done, "done");
            run.AddItems(turns, "turns");

            if (done + turns == 0)
            {
                serviceProvider.GetRequiredService<MoodleSourceWorkspaces>().Purge();
                run.Skip();
            }
        });
}
