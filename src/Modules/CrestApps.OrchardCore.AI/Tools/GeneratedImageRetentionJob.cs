using System.Globalization;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using OrchardCore.Media;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Tools;

/// <summary>
/// Deletes the generated images kept in media (<see cref="MediaGenerateImageTool.MediaFolder"/>) once they are older than
/// <see cref="GeneratedImageMediaOptions.RetentionDays"/>. Registered only while images are kept in media.
/// </summary>
public sealed partial class GeneratedImageRetentionJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "GeneratedImageRetention";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(15);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<GeneratedImageRetentionJob>("AI Generated Image Retention");
        job.Description = LocalizationSource.Create<GeneratedImageRetentionJob>("Deletes the AI-generated images kept in media once they are older than the retention period.");
        job.Schedule = "40 3 * * *";
    }

    /// <summary>
    /// Deletes the files under <see cref="MediaGenerateImageTool.MediaFolder"/> last written before
    /// <paramref name="cutoffUtc"/>, then the month and year folders (<c>yyyy/MM</c>, <c>yyyy</c>) left empty. The folders of
    /// the current month and year are kept, since new images are written there, and nothing outside the folder is touched.
    /// </summary>
    /// <param name="mediaFileStore">The tenant's media.</param>
    /// <param name="cutoffUtc">Files last written before this time are deleted.</param>
    /// <param name="nowUtc">The current time, which names the folders new images go to.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many files and folders were deleted.</returns>
    public static async Task<(int Files, int Folders)> DeleteExpiredAsync(IMediaFileStore mediaFileStore, DateTime cutoffUtc, DateTime nowUtc, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(mediaFileStore);

        if (await mediaFileStore.GetDirectoryInfoAsync(MediaGenerateImageTool.MediaFolder) is null)
        {
            return (0, 0);
        }

        var expired = new List<string>();
        var folders = new List<string>();

        await foreach (var entry in mediaFileStore.GetDirectoryContentAsync(MediaGenerateImageTool.MediaFolder, includeSubDirectories: true).WithCancellation(cancellationToken))
        {
            if (entry.IsDirectory)
            {
                folders.Add(entry.Path);
            }
            else if (entry.LastModifiedUtc < cutoffUtc)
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

        return (deleted, await DeleteEmptyFoldersAsync(mediaFileStore, folders, nowUtc, cancellationToken));
    }

    // Months before years, so a year emptied by its last month goes in the same run. A folder that holds anything is kept:
    // the store may delete a folder with what is in it.
    private static async Task<int> DeleteEmptyFoldersAsync(IMediaFileStore mediaFileStore, List<string> folders, DateTime nowUtc, CancellationToken cancellationToken)
    {
        var currentYear = nowUtc.ToString("yyyy", CultureInfo.InvariantCulture);
        var currentMonth = currentYear + "/" + nowUtc.ToString("MM", CultureInfo.InvariantCulture);
        var deleted = 0;

        foreach (var folder in folders.OrderByDescending(path => path.Length))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var relative = ToRelative(folder);

            if (relative is null || !MonthOrYearFolder().IsMatch(relative) || relative == currentYear || relative == currentMonth)
            {
                continue;
            }

            var empty = true;

            await foreach (var _ in mediaFileStore.GetDirectoryContentAsync(folder).WithCancellation(cancellationToken))
            {
                empty = false;

                break;
            }

            if (empty && await mediaFileStore.TryDeleteDirectoryAsync(folder))
            {
                deleted++;
            }
        }

        return deleted;
    }

    // The folder's path below MediaGenerateImageTool.MediaFolder, or null for anything that is not inside it.
    private static string ToRelative(string path)
    {
        var prefix = MediaGenerateImageTool.MediaFolder + "/";
        var normalized = path?.Replace(Path.DirectorySeparatorChar, '/').Trim('/');

        return normalized is not null && normalized.StartsWith(prefix, StringComparison.Ordinal) ? normalized[prefix.Length..] : null;
    }

    [GeneratedRegex(@"^\d{4}(?:/\d{2})?$", RegexOptions.CultureInvariant)]
    private static partial Regex MonthOrYearFolder();

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var options = serviceProvider.GetRequiredService<IOptions<GeneratedImageMediaOptions>>().Value;

        if (!options.StoreInMedia || options.RetentionDays <= 0)
        {
            run.Skip();

            return;
        }

        var now = serviceProvider.GetRequiredService<IClock>().UtcNow;
        var (files, folders) = await DeleteExpiredAsync(
            serviceProvider.GetRequiredService<IMediaFileStore>(),
            now.AddDays(-options.RetentionDays),
            now,
            cancellationToken);

        if (files == 0 && folders == 0)
        {
            run.Skip();

            return;
        }

        run.AddItems(files, "deleted");
        run.AddItems(folders, "folders-deleted");
    }
}
