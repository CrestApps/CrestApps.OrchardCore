using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;

namespace CrestApps.OrchardCore.Learning.Moodle.Services;

/// <summary>
/// Deletes the uploaded backups and packages nobody has used for some time.
/// </summary>
[BackgroundTask(
    Title = "Delete old Moodle uploads",
    Schedule = "40 2 * * *",
    Description = "Deletes the course backups and packages of Moodle some time after the last run read them.",
    LockTimeout = 1_000,
    LockExpiration = 600_000)]
internal sealed class MoodleSourceCleanupBackgroundTask : IBackgroundTask
{
    /// <inheritdoc />
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => this.RunAsync(async run =>
            run.AddItems(await serviceProvider.GetRequiredService<MoodleSourceCleaner>().DeleteDueAsync(cancellationToken), "done"));
}
