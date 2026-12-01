using CrestApps.OrchardCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.BackgroundTasks;
using OrchardCore.Media;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Tools;

/// <summary>
/// Deletes the generated images kept in media (<see cref="MediaGenerateImageTool.MediaFolder"/>) once they are older than
/// <see cref="GeneratedImageMediaOptions.RetentionDays"/>. Registered only while images are kept in media.
/// </summary>
[BackgroundTask(
    Title = "AI Generated Image Retention",
    Schedule = "40 3 * * *",
    Description = "Deletes the AI-generated images kept in media once they are older than the retention period.",
    LockTimeout = 3_000,
    LockExpiration = 900_000)]
public sealed class GeneratedImageRetentionBackgroundTask : IBackgroundTask
{
    /// <inheritdoc/>
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => this.RunAsync(run => DoWorkCoreAsync(run, serviceProvider, cancellationToken));

    /// <summary>
    /// Deletes the files under <see cref="MediaGenerateImageTool.MediaFolder"/> last written before
    /// <paramref name="cutoffUtc"/>.
    /// </summary>
    /// <param name="mediaFileStore">The tenant's media.</param>
    /// <param name="cutoffUtc">Files last written before this time are deleted.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many files were deleted.</returns>
    public static async Task<int> DeleteExpiredAsync(IMediaFileStore mediaFileStore, DateTime cutoffUtc, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(mediaFileStore);

        if (await mediaFileStore.GetDirectoryInfoAsync(MediaGenerateImageTool.MediaFolder) is null)
        {
            return 0;
        }

        var expired = new List<string>();

        await foreach (var entry in mediaFileStore.GetDirectoryContentAsync(MediaGenerateImageTool.MediaFolder, includeSubDirectories: true).WithCancellation(cancellationToken))
        {
            if (!entry.IsDirectory && entry.LastModifiedUtc < cutoffUtc)
            {
                expired.Add(entry.Path);
            }
        }

        var deleted = 0;

        foreach (var path in expired)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (await mediaFileStore.TryDeleteFileAsync(path))
            {
                deleted++;
            }
        }

        return deleted;
    }

    private static async Task DoWorkCoreAsync(MeasuredTaskRun run, IServiceProvider serviceProvider, CancellationToken cancellationToken)
    {
        var options = serviceProvider.GetRequiredService<IOptions<GeneratedImageMediaOptions>>().Value;

        if (!options.StoreInMedia || options.RetentionDays <= 0)
        {
            run.Skip();

            return;
        }

        var clock = serviceProvider.GetRequiredService<IClock>();
        var deleted = await DeleteExpiredAsync(
            serviceProvider.GetRequiredService<IMediaFileStore>(),
            clock.UtcNow.AddDays(-options.RetentionDays),
            cancellationToken);

        if (deleted == 0)
        {
            run.Skip();

            return;
        }

        run.AddItems(deleted, "deleted");
    }
}
