using System.Globalization;
using CrestApps.OrchardCore.Learning.Moodle.SitePackages;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Records;

/// <summary>
/// A whole Moodle site, from a package the exporter wrote. Its records come from the tables only, also where the course
/// backups inside hold the same, so nothing counts twice.
/// </summary>
public sealed class MoodleSitePackageRecordSource : IMoodleRecordSource
{
    // A text of Moodle can be long, but not as long as this.
    private const int MaxRowSize = 128 * 1024 * 1024;

    // The course that is carried, the one that is compared, and one for who looks at a page.
    private const int OpenCourses = 3;

    private readonly string _folder;
    private readonly IReadOnlyList<string> _folders;
    private readonly SitePackageManifest _manifest;
    private readonly MoodleBackupLimits _limits;
    private readonly string _workspace;
    private readonly List<(string CourseId, string Folder)> _opened = [];
    private readonly SemaphoreSlim _opening = new(1, 1);
    private Dictionary<UInt128, string> _coursesOfFiles;

    private MoodleSitePackageRecordSource(SitePackageManifest manifest, string folder, IReadOnlyList<string> earlier, MoodleBackupLimits limits)
    {
        _manifest = manifest;
        _folder = folder;
        _folders = [folder, .. earlier];
        _limits = limits;
        _workspace = Path.Combine(folder, "opened", Guid.NewGuid().ToString("N"));
        SiteKey = MoodleBackupHead.GetSiteKey(manifest.Site.IdentifierHash);
        Tables = manifest.Tables.Keys.Where(table => File.Exists(GetRecordsPath(table))).ToHashSet(StringComparer.Ordinal);
        Courses =
        [
            .. manifest.Courses
                .Where(course => course.Size > 0)
                .Select(course => new MoodleSourceCourse(course.Id, course.ShortName, course.FullName, course.MadeUtc, MoodleCoursePeople.Included)),
        ];
    }

    /// <inheritdoc />
    public string SiteKey { get; }

    /// <inheritdoc />
    public string WwwRoot => _manifest.Site.WwwRoot;

    /// <inheritdoc />
    public string Release => _manifest.Site.Release;

    /// <inheritdoc />
    public bool HasPeople => Tables.Contains(MoodleTables.Users);

    /// <inheritdoc />
    public bool IsWholeSite => _manifest is { LeavesCoursesOut: false, ActiveSinceUtc: null };

    /// <inheritdoc />
    public IReadOnlySet<string> Tables { get; }

    /// <inheritdoc />
    public IReadOnlyList<MoodleSourceCourse> Courses { get; }

    /// <summary>
    /// Opens a package that is extracted.
    /// </summary>
    /// <param name="manifest">The manifest.</param>
    /// <param name="folder">The folder the package was extracted to.</param>
    /// <param name="earlier">The folders of the packages it is based on, which have the files it leaves out.</param>
    /// <param name="limits">The limits of a course backup.</param>
    /// <returns>The source, or what is missing.</returns>
    public static MoodleRecordSourceResult Open(SitePackageManifest manifest, string folder, IReadOnlyList<string> earlier, MoodleBackupLimits limits)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentNullException.ThrowIfNull(earlier);
        ArgumentNullException.ThrowIfNull(limits);

        var source = new MoodleSitePackageRecordSource(manifest, Path.GetFullPath(folder), earlier, limits);
        var missing = manifest.Tables.Where(table => table.Value.Rows > 0 && !source.Tables.Contains(table.Key)).Select(table => SitePackageFormat.GetRecordsPart(table.Key))
            .Concat(source.Courses.Where(course => !File.Exists(source.GetCoursePath(course.Id))).Select(course => SitePackageFormat.GetCoursePart(course.Id)))
            .FirstOrDefault();

        return missing is null
            ? new MoodleRecordSourceResult { Source = source }
            : new MoodleRecordSourceResult { Error = SitePackageErrors.PartMissing, ErrorDetail = missing };
    }

    /// <inheritdoc />
    public IAsyncEnumerable<MoodleRecord> ReadAsync(string table, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(table);

        return Tables.Contains(table)
            ? MoodleSitePackageRows.ReadAsync(table, GetRecordsPath(table), MaxRowSize, cancellationToken)
            : AsyncEnumerable.Empty<MoodleRecord>();
    }

    /// <inheritdoc />
    public Task<long> CountAsync(string table, CancellationToken cancellationToken = default)
        => Task.FromResult(Tables.Contains(table) ? _manifest.Tables[table].Rows : 0);

    /// <inheritdoc />
    public async Task<MoodleBackupReadResult> ReadCourseAsync(string courseId, CancellationToken cancellationToken = default)
    {
        if (!Courses.Any(course => course.Id == courseId))
        {
            return new MoodleBackupReadResult { Error = MoodleBackupErrors.NoBackupFile, ErrorDetail = courseId };
        }

        await _opening.WaitAsync(cancellationToken);

        try
        {
            if (_opened.FindIndex(opened => opened.CourseId == courseId) is >= 0 and var index)
            {
                var opened = _opened[index];
                _opened.RemoveAt(index);
                _opened.Add(opened);

                return MoodleBackupReader.Read(opened.Folder, _limits);
            }

            // A site has more courses than the disk may have room for once they are extracted.
            while (_opened.Count >= OpenCourses)
            {
                Directory.Delete(_opened[0].Folder, recursive: true);
                _opened.RemoveAt(0);
            }

            var folder = Path.Combine(_workspace, courseId + "-" + Guid.NewGuid().ToString("N")[..8]);
            Directory.CreateDirectory(folder);

            // Extracting is synchronous work on files, which would hold the thread of a request.
            var read = await Task.Run(
                () =>
                {
                    using var archive = new FileStream(GetCoursePath(courseId), FileMode.Open, FileAccess.Read, FileShare.Read);

                    return MoodleBackupReader.ExtractAndRead(archive, folder, _limits, cancellationToken);
                },
                cancellationToken);

            if (!read.Succeeded)
            {
                Directory.Delete(folder, recursive: true);

                return read;
            }

            _opened.Add((courseId, folder));

            return read;
        }
        finally
        {
            _opening.Release();
        }
    }

    /// <inheritdoc />
    public Stream OpenCourseBackup(string courseId)
        => Courses.Any(course => course.Id == courseId)
            ? new FileStream(GetCoursePath(courseId), FileMode.Open, FileAccess.Read, FileShare.Read)
            : null;

    /// <inheritdoc />
    public async Task<Stream> OpenFileAsync(string contentHash, CancellationToken cancellationToken = default)
    {
        if (!SitePackageFormat.IsContentHash(contentHash))
        {
            return null;
        }

        var part = SitePackageFormat.GetFilePart(contentHash);

        if (_folders.Select(folder => Path.Combine(folder, part)).FirstOrDefault(File.Exists) is { } path)
        {
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        }

        // The files of a course itself are in its backup and nowhere else.
        _coursesOfFiles ??= await ReadCoursesOfFilesAsync(cancellationToken);

        if (!_coursesOfFiles.TryGetValue(GetKey(contentHash), out var courseId)
            || !(await ReadCourseAsync(courseId, cancellationToken)).Succeeded
            || _opened.Find(opened => opened.CourseId == courseId).Folder is not { } folder
            || MoodleBackup.GetContentPath(folder, contentHash) is not { } content)
        {
            return null;
        }

        return new FileStream(content, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        _opening.Dispose();

        try
        {
            if (Directory.Exists(_workspace))
            {
                Directory.Delete(_workspace, recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Something still reads a file. The folder goes with the workspace it is in.
        }

        return ValueTask.CompletedTask;
    }

    private async Task<Dictionary<UInt128, string>> ReadCoursesOfFilesAsync(CancellationToken cancellationToken)
    {
        var courses = new Dictionary<UInt128, string>();
        var ids = Courses.ToDictionary(course => course.Id, course => course.Id, StringComparer.Ordinal);

        await foreach (var file in ReadAsync(MoodleTables.Files, cancellationToken))
        {
            // A site can have millions of files: a small key, and one text for each course.
            if (ids.TryGetValue(file.Get("courseid") ?? string.Empty, out var id) && SitePackageFormat.IsContentHash(file.Get("contenthash")))
            {
                courses.TryAdd(GetKey(file.Get("contenthash")), id);
            }
        }

        return courses;
    }

    private static UInt128 GetKey(string contentHash)
        => UInt128.Parse(contentHash.AsSpan(0, 32), NumberStyles.HexNumber, CultureInfo.InvariantCulture);

    private string GetRecordsPath(string table)
        => Path.Combine(_folder, SitePackageFormat.GetRecordsPart(table));

    private string GetCoursePath(string courseId)
        => Path.Combine(_folder, SitePackageFormat.GetCoursePart(courseId));
}
