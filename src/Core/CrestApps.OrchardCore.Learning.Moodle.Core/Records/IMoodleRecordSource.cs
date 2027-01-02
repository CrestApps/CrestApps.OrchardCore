namespace CrestApps.OrchardCore.Learning.Moodle.Core.Records;

/// <summary>
/// Where the records of one Moodle site are read from, such as its course backups. Every source gives the same rows, with
/// the ids Moodle gave them, so what carries a record doesn't know which source it came from.
/// </summary>
public interface IMoodleRecordSource : IAsyncDisposable
{
    /// <summary>
    /// Gets the key of the Moodle site, which every source identifier made from it starts with.
    /// </summary>
    string SiteKey { get; }

    /// <summary>
    /// Gets the address of the Moodle site, or <see langword="null"/>.
    /// </summary>
    string WwwRoot { get; }

    /// <summary>
    /// Gets the Moodle release, such as <c>4.5.1 (Build: 20241202)</c>.
    /// </summary>
    string Release { get; }

    /// <summary>
    /// Gets whether the source has people and their records.
    /// </summary>
    bool HasPeople { get; }

    /// <summary>
    /// Gets whether the source has everything of the site, so what it does not have is not in Moodle any more.
    /// </summary>
    bool IsWholeSite => false;

    /// <summary>
    /// Gets the tables the source can give. A table that is not in it may have rows in Moodle that this source can't know
    /// of, which is not the same as having none.
    /// </summary>
    IReadOnlySet<string> Tables { get; }

    /// <summary>
    /// Gets the courses whose content the source has.
    /// </summary>
    IReadOnlyList<MoodleSourceCourse> Courses { get; }

    /// <summary>
    /// Reads the rows of a table, each once, without keeping them in memory.
    /// </summary>
    /// <param name="table">The table, one of <see cref="MoodleTables"/>.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The rows; none for a table the source can't give.</returns>
    IAsyncEnumerable<MoodleRecord> ReadAsync(string table, CancellationToken cancellationToken = default);

    /// <summary>
    /// Counts the rows of a table.
    /// </summary>
    /// <param name="table">The table, one of <see cref="MoodleTables"/>.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The number of rows.</returns>
    Task<long> CountAsync(string table, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the content of a course.
    /// </summary>
    /// <param name="courseId">The id of the course in Moodle.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The course, or why it can't be read.</returns>
    Task<MoodleBackupReadResult> ReadCourseAsync(string courseId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens the backup of a course as Moodle wrote it.
    /// </summary>
    /// <param name="courseId">The id of the course in Moodle.</param>
    /// <returns>The backup, or <see langword="null"/> when the source keeps only what was in it.</returns>
    Stream OpenCourseBackup(string courseId)
        => null;

    /// <summary>
    /// Opens a file by its content hash, as the <see cref="MoodleTables.Files"/> rows name it.
    /// </summary>
    /// <param name="contentHash">The hash.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The file, or <see langword="null"/> when the source doesn't have it.</returns>
    Task<Stream> OpenFileAsync(string contentHash, CancellationToken cancellationToken = default);
}
