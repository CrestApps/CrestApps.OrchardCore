using CrestApps.OrchardCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;

namespace CrestApps.OrchardCore.DncRegistry.RegistryFiles.Services;

/// <summary>
/// Reads the registry files that wait, and goes on with one that stopped.
/// </summary>
[BackgroundTask(
    Title = "Do-not-call registry files",
    Schedule = "*/10 * * * *",
    Description = "Reads uploaded files of national do-not-call registries into the site's copy.",
    LockTimeout = 3_000,
    LockExpiration = 30_000)]
public sealed class RegistryFilesBackgroundTask : IBackgroundTask
{
    /// <inheritdoc/>
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        // The manager holds a lock of its own for as long as a large file takes.
        => BackgroundTaskTelemetry.RunAsync(
            nameof(RegistryFilesBackgroundTask),
            async run =>
            {
                var count = await serviceProvider.GetRequiredService<IRegistryFileManager>().ProcessAsync(cancellationToken);

                if (count == 0)
                {
                    run.Skip();

                    return;
                }

                run.AddItems(count, "read");
            });
}
