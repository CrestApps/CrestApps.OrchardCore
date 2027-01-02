using System.Security.Cryptography;
using CrestApps.OrchardCore.ContentTransfer;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Finds the backup of a course in what a run reads, and lends it to the importer of courses, which reads only files of
/// the content transfer store.
/// </summary>
public sealed class MoodleCourseBackups
{
    /// <summary>
    /// The folder of the content transfer store the lent backups are in.
    /// </summary>
    internal const string FolderName = "moodle";

    private readonly IMoodleSourceStore _sources;
    private readonly MoodleSourceFiles _files;
    private readonly IContentTransferFileStore _transferFiles;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleCourseBackups"/> class.
    /// </summary>
    /// <param name="sources">The sources.</param>
    /// <param name="files">The stored backups.</param>
    /// <param name="transferFiles">The files the importer reads.</param>
    public MoodleCourseBackups(IMoodleSourceStore sources, MoodleSourceFiles files, IContentTransferFileStore transferFiles)
    {
        _sources = sources;
        _files = files;
        _transferFiles = transferFiles;
    }

    /// <summary>
    /// Gets the hash of the backup of a course, which says whether it is another one than before.
    /// </summary>
    /// <param name="context">The run.</param>
    /// <param name="courseId">The id of the course in Moodle.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The hash, or <see langword="null"/> when there is no backup of the course.</returns>
    public async Task<string> FindHashAsync(MoodleCarryContext context, string courseId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Source.OpenCourseBackup(courseId) is not { } backup)
        {
            return (await FindFileAsync(context, courseId, cancellationToken))?.Hash;
        }

        await using (backup)
        {
            return Convert.ToHexStringLower(await SHA256.HashDataAsync(backup, cancellationToken));
        }
    }

    /// <summary>
    /// Lets something read the backup of a course from the content transfer store, where it is only as long as that takes.
    /// </summary>
    /// <typeparam name="T">What the reader gives.</typeparam>
    /// <param name="context">The run.</param>
    /// <param name="courseId">The id of the course in Moodle.</param>
    /// <param name="read">The reader, which is given the name of the file in the store.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What the reader gave.</returns>
    public async Task<T> LendAsync<T>(MoodleCarryContext context, string courseId, Func<string, Task<T>> read, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(read);

        string path;

        await using (var backup = context.Source.OpenCourseBackup(courseId) ?? await OpenFileAsync(context, courseId, cancellationToken))
        {
            path = await _transferFiles.CreateFileFromStreamAsync($"{FolderName}/{context.Run.ItemId}/{courseId}.mbz", backup, overwrite: true);
        }

        try
        {
            return await read(path);
        }
        finally
        {
            await _transferFiles.TryDeleteFileAsync(path);
        }
    }

    private async Task<Stream> OpenFileAsync(MoodleCarryContext context, string courseId, CancellationToken cancellationToken)
        => await FindFileAsync(context, courseId, cancellationToken) is { } file && await _files.OpenAsync(file.StorageKey, cancellationToken) is { } stream
            ? stream
            : throw new FileNotFoundException($"The backup of the Moodle course '{courseId}' is not stored any more.");

    // Of two backups of a course, the later one counts.
    private async Task<MoodleSourceFile> FindFileAsync(MoodleCarryContext context, string courseId, CancellationToken cancellationToken)
        => (await _sources.FindByIdAsync(context.SourceId, cancellationToken))?.Files
            .Where(file => file.Course?.Id == courseId)
            .MaxBy(file => file.Course.TakenUtc);
}
