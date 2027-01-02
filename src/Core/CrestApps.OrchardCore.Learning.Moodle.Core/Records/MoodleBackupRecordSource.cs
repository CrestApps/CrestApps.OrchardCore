using System.Runtime.CompilerServices;
using System.Xml;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Records;

/// <summary>
/// Course backups of one Moodle site as a source of records. Anyone who may back up a course in Moodle's pages can make
/// them. They don't have what belongs to the whole site: cohorts, the category tree, learning plans and issued badges.
/// </summary>
public sealed class MoodleBackupRecordSource : IMoodleRecordSource
{
    private readonly MoodleBackupLimits _limits;
    private readonly IReadOnlyList<CourseBackup> _backups;

    private MoodleBackupRecordSource(IReadOnlyList<CourseBackup> backups, MoodleBackupLimits limits)
    {
        _backups = backups;
        _limits = limits;
        Courses = [.. backups.Select(backup => backup.Course)];
        HasPeople = backups.Any(backup => backup.HasPeople);
        Tables = MoodleBackupTables.Parts
            .Where(part => HasPeople || !part.IsAboutPeople)
            .Select(part => part.Table)
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <inheritdoc />
    public string SiteKey => _backups[0].Head.SiteKey;

    /// <inheritdoc />
    public string WwwRoot => _backups[0].Head.WwwRoot;

    /// <inheritdoc />
    public string Release => _backups[0].Head.Release;

    /// <inheritdoc />
    public bool HasPeople { get; }

    /// <inheritdoc />
    public IReadOnlySet<string> Tables { get; }

    /// <inheritdoc />
    public IReadOnlyList<MoodleSourceCourse> Courses { get; }

    /// <summary>
    /// Opens extracted backups as one source. Of several backups of a course only the newest is used.
    /// </summary>
    /// <param name="folders">The folders the backups were extracted into.</param>
    /// <param name="limits">The limits.</param>
    /// <returns>The source, or why the backups were refused.</returns>
    public static MoodleBackupRecordSourceResult Open(IReadOnlyCollection<string> folders, MoodleBackupLimits limits)
    {
        ArgumentNullException.ThrowIfNull(folders);
        ArgumentNullException.ThrowIfNull(limits);

        var backups = new List<CourseBackup>();

        foreach (var folder in folders)
        {
            var head = MoodleBackupHead.Read(folder, limits);

            if (head.Error is not null)
            {
                return new MoodleBackupRecordSourceResult { Error = head.Error, ErrorDetail = head.ErrorDetail };
            }

            backups.Add(new CourseBackup(Path.GetFullPath(folder), head));
        }

        if (backups.Count == 0)
        {
            return new MoodleBackupRecordSourceResult { Error = MoodleBackupErrors.NoBackupFile };
        }

        if (backups.FirstOrDefault(backup => backup.Head.SiteKey != backups[0].Head.SiteKey) is { } other)
        {
            return new MoodleBackupRecordSourceResult { Error = MoodleBackupErrors.SeveralSites, ErrorDetail = other.Head.WwwRoot };
        }

        // The newest first: what several backups have, such as a person, is as the newest one has it.
        var ordered = backups.OrderByDescending(backup => backup.Head.MadeUtc).ToList();
        var newest = ordered.DistinctBy(backup => backup.Course.Id, StringComparer.Ordinal).ToList();

        return new MoodleBackupRecordSourceResult
        {
            Source = new MoodleBackupRecordSource(newest, limits),
            Older = [.. ordered.Except(newest).Select(backup => backup.Course)],
        };
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<MoodleRecord> ReadAsync(string table, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(table);

        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var backup in _backups)
        {
            // The files are on this computer, and a row takes microseconds: let others have the thread between backups.
            await Task.Yield();

            foreach (var part in MoodleBackupTables.Parts.Where(part => part.Table == table && (backup.HasPeople || !part.IsAboutPeople)))
            {
                foreach (var record in backup.Read(part, _limits.MaxXmlCharacters))
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    if (!part.IsShared || seen.Add(record.Id))
                    {
                        yield return record;
                    }
                }
            }
        }
    }

    /// <inheritdoc />
    public async Task<long> CountAsync(string table, CancellationToken cancellationToken = default)
    {
        var count = 0L;

        await foreach (var _ in ReadAsync(table, cancellationToken))
        {
            count++;
        }

        return count;
    }

    /// <inheritdoc />
    public Task<MoodleBackupReadResult> ReadCourseAsync(string courseId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var backup = _backups.FirstOrDefault(backup => backup.Course.Id == courseId);

        return Task.FromResult(backup is null
            ? new MoodleBackupReadResult { Error = MoodleBackupErrors.NoBackupFile, ErrorDetail = courseId }
            : MoodleBackupReader.Read(backup.Folder, _limits));
    }

    /// <inheritdoc />
    public Task<Stream> OpenFileAsync(string contentHash, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var path = _backups
            .Select(backup => MoodleBackup.GetContentPath(backup.Folder, contentHash))
            .FirstOrDefault(path => path is not null);

        return Task.FromResult<Stream>(path is null ? null : new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read));
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
        => ValueTask.CompletedTask;

    private sealed class CourseBackup
    {
        private readonly List<(string Id, string Module, string Name, string Directory)> _activities;

        public CourseBackup(string folder, MoodleBackupHead head)
        {
            Folder = folder;
            Head = head;
            Course = new MoodleSourceCourse(
                MoodleBackupReader.Value(head.Information, "original_course_id"),
                MoodleBackupReader.Value(head.Information, "original_course_shortname"),
                MoodleBackupReader.Value(head.Information, "original_course_fullname"),
                head.MadeUtc,
                head.Setting("users") != "1" ? MoodleCoursePeople.NotIncluded
                    : head.Setting("anonymize") == "1" ? MoodleCoursePeople.Anonymized
                    : MoodleCoursePeople.Included);

            _activities = (head.Information.Element("contents")?.Element("activities")?.Elements("activity") ?? [])
                .Select(activity => (
                    MoodleBackupReader.Value(activity, "moduleid"),
                    MoodleBackupReader.Value(activity, "modulename"),
                    MoodleBackupReader.Value(activity, "title"),
                    MoodleBackupReader.Value(activity, "directory")))
                .ToList();
        }

        public string Folder { get; }

        public MoodleBackupHead Head { get; }

        public MoodleSourceCourse Course { get; }

        public bool HasPeople => Course.People == MoodleCoursePeople.Included;

        public IEnumerable<MoodleRecord> Read(MoodleBackupTablePart part, long maxCharacters)
        {
            if (part.Module is null)
            {
                var path = Path.Combine(Folder, part.File);

                return File.Exists(path) ? MoodleRecordXml.Read(path, part, Constants(part, null), maxCharacters) : [];
            }

            return _activities
                .Where(activity => part.Module == MoodleBackupTablePart.AnyModule || part.Module == activity.Module)
                .Select(activity => (Activity: activity, Path: Find(activity.Directory, part.File)))
                .Where(file => file.Path is not null)
                .SelectMany(file =>
                {
                    var constants = Constants(part, file.Activity.Id);
                    var (instance, context) = part.Table == MoodleTables.CourseModules || part.Constants.Values.Contains(MoodleBackupTables.Context)
                        ? ReadRoot(file.Activity.Directory, file.Activity.Module)
                        : default;

                    if (part.Table == MoodleTables.CourseModules)
                    {
                        constants["name"] = file.Activity.Name;
                        constants["instance"] = instance;
                    }
                    else if (context is not null)
                    {
                        constants["contextid"] = context;
                    }

                    return MoodleRecordXml.Read(file.Path, part, constants, maxCharacters);
                });
        }

        private Dictionary<string, string> Constants(MoodleBackupTablePart part, string moduleId)
            => part.Constants.ToDictionary(
                constant => constant.Key,
                constant => constant.Value switch
                {
                    "{course}" => Course.Id,
                    "{module}" => moduleId,
                    MoodleBackupTables.Context => null,
                    var value => value,
                },
                StringComparer.Ordinal);

        private string Find(string directory, string file)
            => MoodleBackupHead.Combine(Folder, directory, file) is { } path && File.Exists(Path.Combine(Folder, path))
                ? Path.Combine(Folder, path)
                : null;

        // The id of the activity in the table of its kind is on the root of the file of that kind, and so is its context,
        // by which the rows of files name it.
        private (string Instance, string Context) ReadRoot(string directory, string module)
        {
            if (Find(directory, module + ".xml") is not { } path)
            {
                return default;
            }

            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                using var reader = XmlReader.Create(stream, MoodleXml.Settings());

                return reader.MoveToContent() == XmlNodeType.Element ? (reader.GetAttribute("id"), reader.GetAttribute("contextid")) : default;
            }
            catch (XmlException)
            {
                return default;
            }
        }
    }
}
