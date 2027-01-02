namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Makes and changes the sources of runs.
/// </summary>
public interface IMoodleSourceService
{
    /// <summary>
    /// Makes an empty source.
    /// </summary>
    /// <param name="title">The title, or <see langword="null"/> to use the address of the Moodle site once it is known.</param>
    /// <param name="userId">The id of the user who makes it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The source.</returns>
    Task<MoodleSource> CreateAsync(string title, string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads a course backup and adds it to a source.
    /// </summary>
    /// <param name="sourceId">The source.</param>
    /// <param name="name">The name of the file.</param>
    /// <param name="content">The file, readable and seekable.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The backup, or why it was refused.</returns>
    Task<MoodleSourceResult> AddFileAsync(string sourceId, string name, Stream content, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes a backup out of a source and deletes its file.
    /// </summary>
    /// <param name="sourceId">The source.</param>
    /// <param name="fileId">The backup.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether it was removed.</returns>
    Task<MoodleSourceResult> RemoveFileAsync(string sourceId, string fileId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a source with its files. What its runs carried stays.
    /// </summary>
    /// <param name="sourceId">The source.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether it was deleted.</returns>
    Task<MoodleSourceResult> DeleteAsync(string sourceId, CancellationToken cancellationToken = default);
}
