using System.Globalization;
using CrestApps.OrchardCore.Learning.Moodle.SitePackages;
using CrestApps.OrchardCore.MoodleExporter.Configuration;
using CrestApps.OrchardCore.MoodleExporter.Courses;
using CrestApps.OrchardCore.MoodleExporter.Database;
using CrestApps.OrchardCore.MoodleExporter.Files;
using CrestApps.OrchardCore.MoodleExporter.Tables;

namespace CrestApps.OrchardCore.MoodleExporter.Running;

/// <summary>
/// Makes a package, one step after the other. What a step completed stays when the next try begins.
/// </summary>
internal sealed class ExportRunner
{
    private const string FileList = "files.txt";

    private readonly ExporterOptions _options;
    private readonly IExporterConsole _console;
    private readonly TimeProvider _time;

    private ExportSource _source;
    private MoodleSite _site;
    private EarlierPackage _earlier;
    private ExportState _state;
    private SitePackageKey _key;
    private string _work;

    /// <summary>
    /// Initializes a new instance of the <see cref="ExportRunner"/> class.
    /// </summary>
    /// <param name="options">The options.</param>
    /// <param name="console">The person who runs it.</param>
    /// <param name="time">The time.</param>
    public ExportRunner(ExporterOptions options, IExporterConsole console, TimeProvider time)
    {
        _options = options;
        _console = console;
        _time = time;
    }

    /// <summary>
    /// Makes the package.
    /// </summary>
    /// <param name="cancellationToken">A token to stop.</param>
    /// <returns><see langword="true"/> when everything is in it, or <see langword="false"/> when something had to stay behind.</returns>
    public async Task<bool> RunAsync(CancellationToken cancellationToken)
    {
        _source = await ExportSource.ReadAsync(_options, _console, cancellationToken);
        IReadOnlyList<SitePackageCourse> courses;

        // The preview has its own look at the database: backups may take hours, and a transaction shouldn't.
        await using (var database = await MoodleDatabase.OpenAsync(_source.Database, cancellationToken))
        {
            _site = await MoodleSite.ReadAsync(database, cancellationToken);
            _earlier = await EarlierPackage.ReadAsync(_options, _site, cancellationToken);
            courses = await ReadCoursesAsync(database, cancellationToken);
            await PreviewAsync(database, courses, cancellationToken);
        }

        if (_options.Has("--preview"))
        {
            return true;
        }

        if (!_options.Has("--yes") && (!_console.CanAsk || _console.Ask("Make the package? (y/n)")?.StartsWith("y", StringComparison.OrdinalIgnoreCase) != true))
        {
            throw new ExporterException("Nothing was made. Add --yes to start without being asked.");
        }

        _work = Path.Combine(_options.Output, "work");
        CreatePrivateFolder(_options.Output);
        CreatePrivateFolder(_work);

        // Two at once would write over each other.
        await using (var held = Hold())
        {
            await BeginAsync(courses, cancellationToken);

            // The last try may have been stopped while it cleaned up.
            if (!File.Exists(Path.Combine(_options.Output, _state.Manifest.PackageId + SitePackageFormat.ManifestExtension)))
            {
                await AddCoursesAsync(cancellationToken);
                await AddRecordsAsync(cancellationToken);
                await WriteVolumesAsync(cancellationToken);
            }

            // The state goes last: it is what says that the package is complete.
            ClearWork();
        }

        Directory.Delete(_work, recursive: true);

        return Report();
    }

    private async Task<List<SitePackageCourse>> ReadCoursesAsync(MoodleDatabase database, CancellationToken cancellationToken)
    {
        var courses = new List<SitePackageCourse>();

        await foreach (var reader in database.ReadAsync($"SELECT id, shortname, fullname FROM {{course}} WHERE id <> {_site.FrontPageId.ToString(CultureInfo.InvariantCulture)} ORDER BY id", cancellationToken))
        {
            courses.Add(new SitePackageCourse
            {
                Id = MoodleDatabase.GetText(reader, 0),
                ShortName = MoodleDatabase.GetText(reader, 1),
                FullName = MoodleDatabase.GetText(reader, 2),
            });
        }

        var known = courses.Select(course => long.Parse(course.Id, CultureInfo.InvariantCulture)).ToHashSet();

        if ((_options.Courses ?? []).Concat(_options.WithoutCourses).FirstOrDefault(id => !known.Contains(id)) is > 0 and var unknown)
        {
            throw new ExporterException($"This Moodle has no course {unknown}.");
        }

        return [.. courses.Where(course => long.Parse(course.Id, CultureInfo.InvariantCulture) is var id
            && (_options.Courses is null || _options.Courses.Contains(id))
            && !_options.WithoutCourses.Contains(id))];
    }

    private ExportScope GetScope()
        => new(
            _site.FrontPageId,
            _options.Courses,
            _options.WithoutCourses,
            _options.ActiveSinceUtc is { } since ? new DateTimeOffset(since).ToUnixTimeSeconds() : null,
            _options.Has("--passwords"));

    private async Task PreviewAsync(MoodleDatabase database, IReadOnlyList<SitePackageCourse> courses, CancellationToken cancellationToken)
    {
        var counts = await new RecordExporter(database, GetScope(), _console).CountAsync(cancellationToken);

        _console.Write($"Moodle {_site.Release} at {_source.WwwRoot}");

        if (_site.Remark is { } remark)
        {
            _console.Write(remark);
        }

        _console.Write(string.Empty);
        _console.Write($"  {counts.GetValueOrDefault(ExportedTables.Users):N0} people");
        _console.Write($"  {courses.Count:N0} courses");
        _console.Write($"  {counts.Where(count => !IsCountedOnly(count.Key)).Sum(count => count.Value):N0} rows of {counts.Count(count => !IsCountedOnly(count.Key)):N0} tables");

        foreach (var (table, count) in counts.Where(count => count.Value > 0 && IsCountedOnly(count.Key)))
        {
            _console.Write($"  {count:N0} rows of the table '{table}' are only counted. They are not moved.");
        }

        _console.Write(_options.Has("--passwords") ? "  The hashes of the passwords go along." : "  No passwords.");

        if (_options.Has("--passwords") && _source.HasPeppers)
        {
            _console.Write("  config.php has peppers ($CFG->passwordpeppers), which are not exported. Enter them on the page of the move, or nobody can sign in with the old password.");
        }

        if (_options.ActiveSinceUtc is { } since)
        {
            _console.Write($"  Without the people who haven't been on the site since {since:yyyy-MM-dd}.");
        }

        if (_options.Has("--no-files"))
        {
            _console.Write("  Without the files people handed in, attached or uploaded.");
        }

        if (_earlier.PackageIds.Count > 0)
        {
            _console.Write($"  Only the files the package {_earlier.PackageIds[0]} doesn't have.");
        }

        _console.Write(string.Empty);
    }

    private static bool IsCountedOnly(string table)
        => ExportedTables.All.Any(exported => exported.Name == table && exported.IsCountedOnly);

    private FileStream Hold()
    {
        try
        {
            return new FileStream(Path.Combine(_work, ".held"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            throw new ExporterException($"Another export is writing to {_options.Output}.");
        }
    }

    private async Task BeginAsync(IReadOnlyList<SitePackageCourse> courses, CancellationToken cancellationToken)
    {
        var fingerprint = $"{_options.GetFingerprint()}\n{_site.IdentifierHash}";
        _state = _options.Has("--again") ? null : await ExportState.ReadAsync(_work, cancellationToken);

        if (_state is not null && _state.Fingerprint != fingerprint)
        {
            throw new ExporterException($"{_work} has an export that was stopped and had other options. Run it again with those, or start from the beginning with --again.");
        }

        if (_options.Has("--encrypt"))
        {
            var passphrase = Environment.GetEnvironmentVariable("MOODLE_EXPORT_PASSPHRASE")
                ?? (_console.CanAsk ? _console.Ask("Type the passphrase of the package. Without it, nobody can open the package:", isSecret: true) : null);

            if (passphrase is not { Length: >= 12 })
            {
                throw new ExporterException("The passphrase needs at least 12 characters. Type it when asked, or give it with the variable MOODLE_EXPORT_PASSPHRASE.");
            }

            _key = _state is null ? SitePackageKey.Create(passphrase)
                : SitePackageKey.Open(_state.Manifest.Encryption, passphrase)
                ?? throw new ExporterException("The export that was stopped had another passphrase. Type that one, or start from the beginning with --again.");
        }

        if (_state is not null)
        {
            _console.Write($"Going on with {_state.Manifest.PackageId}.");

            return;
        }

        ClearWork();
        ExportState.Delete(_work);

        _state = new ExportState
        {
            Fingerprint = fingerprint,
            Manifest = new SitePackageManifest
            {
                PackageId = $"moodle-{_site.IdentifierHash[..8]}-{_time.GetUtcNow():yyyyMMddHHmmss}",
                Exporter = typeof(ExportRunner).Assembly.GetName().Version?.ToString(3),
                Site = new SitePackageSite { WwwRoot = _source.WwwRoot, IdentifierHash = _site.IdentifierHash, Release = _site.Release },
                HasPasswords = _options.Has("--passwords"),
                ActiveSinceUtc = _options.ActiveSinceUtc,
                LeavesCoursesOut = _options.Courses is not null || _options.WithoutCourses.Count > 0,
                Encryption = _key?.Encryption,
                BasedOn = [.. _earlier.PackageIds],
                Courses = [.. _options.Has("--no-backups") ? [] : courses],
            },
        };

        _state.Write(_work);
    }

    private void ClearWork()
    {
        foreach (var folder in Directory.EnumerateDirectories(_work))
        {
            Directory.Delete(folder, recursive: true);
        }

        File.Delete(Path.Combine(_work, FileList));
    }

    private async Task AddCoursesAsync(CancellationToken cancellationToken)
    {
        // The records come after the courses, so a record can name something newer than its course backup but not the
        // other way around.
        if (_state.HasRecords || _state.Manifest.Courses.Count == 0)
        {
            return;
        }

        var folder = CreatePrivateFolder(Path.Combine(_work, SitePackageFormat.CoursesFolder));
        var isBusy = false;

        if (_options.Backups is not null)
        {
            await CopyBackupsAsync(folder, cancellationToken);

            return;
        }

        if (!OperatingSystem.IsWindows() && Environment.IsPrivilegedProcess)
        {
            throw new ExporterException("Moodle's backup command would leave files in moodledata that the web server can't change. Run the exporter as the account of the web server: sudo -u www-data ./moodle-exporter …");
        }

        var command = new MoodleBackupCommand(_options.Php, _options.Moodle ?? throw new ExporterException("Give the folder of Moodle with --moodle, or use --backups with course backups made on Moodle's pages."));

        foreach (var (index, course) in _state.Manifest.Courses.Index())
        {
            if (course.Size > 0 || course.Failure is not null)
            {
                continue;
            }

            if (isBusy && _options.Pause > TimeSpan.Zero)
            {
                await Task.Delay(_options.Pause, _time, cancellationToken);
            }

            isBusy = true;
            _console.Write($"Course {index + 1} of {_state.Manifest.Courses.Count}: {course.FullName}");

            var temporary = Path.Combine(_work, "course");
            DeleteFolder(temporary);
            CreatePrivateFolder(temporary);
            var (path, failure) = await command.RunAsync(course.Id, temporary, cancellationToken);

            await KeepAsync(course, path, failure, folder, cancellationToken);
            DeleteFolder(temporary);
        }
    }

    private async Task CopyBackupsAsync(string folder, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(_options.Backups))
        {
            throw new ExporterException($"There is no folder {_options.Backups}.");
        }

        var newest = new Dictionary<string, (string Path, DateTime MadeUtc)>(StringComparer.Ordinal);

        foreach (var path in Directory.EnumerateFiles(_options.Backups, "*.mbz").Order(StringComparer.Ordinal))
        {
            if (await CourseBackupFile.ReadAsync(path, cancellationToken) is not { } backup)
            {
                _console.Write($"  {Path.GetFileName(path)} isn't a course backup.");
            }
            else if (backup.SiteHash != _site.IdentifierHash)
            {
                _console.Write($"  {Path.GetFileName(path)} is from another Moodle.");
            }
            else if (!newest.TryGetValue(backup.CourseId, out var other) || other.MadeUtc < backup.MadeUtc)
            {
                newest[backup.CourseId] = (path, backup.MadeUtc);
            }
        }

        foreach (var course in _state.Manifest.Courses.Where(course => course.Size == 0 && course.Failure is null))
        {
            var (path, _) = newest.GetValueOrDefault(course.Id);
            await KeepAsync(course, path, path is null ? "The folder of --backups has no backup of this course." : null, folder, cancellationToken, isCopy: true);
        }
    }

    private async Task KeepAsync(SitePackageCourse course, string path, string failure, string folder, CancellationToken cancellationToken, bool isCopy = false)
    {
        var backup = path is null ? null : await CourseBackupFile.ReadAsync(path, cancellationToken);

        if (backup is null || backup.CourseId != course.Id)
        {
            course.Failure = failure ?? "The file the backup command wrote isn't a backup of this course.";
            _console.Write($"  No backup of '{course.FullName}' ({course.Id}): {course.Failure}");
        }
        else
        {
            var target = Path.Combine(folder, course.Id + ".mbz");

            if (isCopy)
            {
                File.Copy(path, target, overwrite: true);
            }
            else
            {
                File.Move(path, target, overwrite: true);
            }

            course.MadeUtc = backup.MadeUtc;
            course.Size = new FileInfo(target).Length;
        }

        _state.Write(_work);
    }

    private async Task AddRecordsAsync(CancellationToken cancellationToken)
    {
        if (_state.HasRecords)
        {
            return;
        }

        _console.Write("Records");

        // All tables are of one moment, so a try that was stopped writes all of them again.
        var folder = Path.Combine(_work, SitePackageFormat.RecordsFolder);
        DeleteFolder(folder);
        CreatePrivateFolder(folder);

        await using var database = await MoodleDatabase.OpenAsync(_source.Database, cancellationToken);
        var exporter = new RecordExporter(database, GetScope(), _console);
        var manifest = _state.Manifest;
        manifest.SnapshotUtc = _time.GetUtcNow().UtcDateTime;

        var files = new SortedDictionary<string, long>(StringComparer.Ordinal);
        var earlier = new HashSet<string>(StringComparer.Ordinal);
        var missing = 0L;

        manifest.Tables = await exporter.ExportAsync(folder, AddFile, cancellationToken);
        manifest.MissingTables = [.. exporter.GetMissingTables()];
        manifest.Files = new SitePackageFiles { Count = files.Count, Size = files.Values.Sum(), Earlier = earlier.Count, Missing = missing };

        await File.WriteAllLinesAsync(Path.Combine(_work, FileList), files.Select(file => FormattableString.Invariant($"{file.Key} {file.Value}")), cancellationToken);
        _state.HasRecords = true;
        _state.Write(_work);

        void AddFile(IDictionary<string, string> row)
        {
            if (_options.Has("--no-files") || !MoodleFileStore.IsNeeded(row) || row["contenthash"] is not { } hash || !SitePackageFormat.IsContentHash(hash))
            {
                return;
            }

            if (_earlier.Files.Contains(hash))
            {
                earlier.Add(hash);
            }
            else if (!files.ContainsKey(hash))
            {
                var file = new FileInfo(_source.Files.GetPath(hash));

                if (file.Exists)
                {
                    files[hash] = file.Length;
                }
                else
                {
                    missing++;
                    row["missing"] = "1";
                    _console.Write($"  The content of '{row["filename"]}' isn't in Moodle's files ({row["component"]}, {row["filearea"]}, {row["itemid"]}, record {row["id"]}).");
                }
            }
        }
    }

    private async Task WriteVolumesAsync(CancellationToken cancellationToken)
    {
        _console.Write("Package");

        var manifest = _state.Manifest;
        var files = (await File.ReadAllLinesAsync(Path.Combine(_work, FileList), cancellationToken)).Select(line => line.Split(' ')).ToList();
        var parts = manifest.Tables.Keys
            .Select(table => (Name: SitePackageFormat.GetRecordsPart(table), Path: Path.Combine(_work, SitePackageFormat.RecordsFolder, table + ".jsonl")))
            .Where(part => File.Exists(part.Path))
            .Concat(manifest.Courses.Where(course => course.Size > 0).Select(course => (Name: SitePackageFormat.GetCoursePart(course.Id), Path: Path.Combine(_work, SitePackageFormat.CoursesFolder, course.Id + ".mbz"))))
            .Select(part => new SitePackagePart(part.Name, part.Path, new FileInfo(part.Path).Length))
            .Concat(files.Select(file => new SitePackagePart(SitePackageFormat.GetFilePart(file[0]), _source.Files.GetPath(file[0]), long.Parse(file[1], CultureInfo.InvariantCulture))));

        await SitePackageWriter.WriteVolumesAsync(manifest, parts, _options.Output, _options.VolumeSize, _key, volume =>
        {
            manifest.Volumes.Add(volume);
            _state.Write(_work);
            _console.Write($"  {volume.Name}");
        }, cancellationToken);

        await File.WriteAllLinesAsync(
            Path.Combine(_options.Output, manifest.PackageId + EarlierPackage.ListExtension),
            _earlier.Files.Union(files.Select(file => file[0])).Order(StringComparer.Ordinal),
            cancellationToken);

        // The manifest makes the package complete, so it comes last.
        await SitePackageWriter.WriteManifestAsync(manifest, _options.Output, cancellationToken);
    }

    private bool Report()
    {
        var manifest = _state.Manifest;
        var failed = manifest.Courses.Count(course => course.Failure is not null);

        _console.Write(string.Empty);
        _console.Write($"The package {manifest.PackageId} is complete: {manifest.Volumes.Count:N0} files of together {manifest.Volumes.Sum(volume => volume.Size) / 1024 / 1024:N0} MB and the file {manifest.PackageId}{SitePackageFormat.ManifestExtension}. Upload all of them on 'Move from Moodle'.");
        _console.Write($"Keep {manifest.PackageId}{EarlierPackage.ListExtension} here: a later package needs it.");

        foreach (var (name, table) in manifest.Tables)
        {
            if (table.UnknownColumns.Count > 0)
            {
                _console.Write($"  The table '{name}' has columns the exporter doesn't know: {string.Join(", ", table.UnknownColumns)}");
            }

            if (table.MissingColumns.Count > 0)
            {
                _console.Write($"  The table '{name}' doesn't have: {string.Join(", ", table.MissingColumns)}");
            }
        }

        if (manifest.MissingTables.Count > 0)
        {
            _console.Write($"  This Moodle doesn't have the tables: {string.Join(", ", manifest.MissingTables)}");
        }

        if (manifest.Files.Missing > 0)
        {
            _console.Write($"  {manifest.Files.Missing:N0} files are not in Moodle's own store. They are named above.");
        }

        foreach (var course in manifest.Courses.Where(course => course.Failure is not null))
        {
            _console.Write($"  The course '{course.FullName}' ({course.Id}) has no backup: {course.Failure}");
        }

        return failed == 0 && manifest.Files.Missing == 0;
    }

    private static string CreatePrivateFolder(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            return Directory.CreateDirectory(path).FullName;
        }

        // Names, grades and perhaps hashes of passwords are in it: for nobody but the one who runs this.
        return Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute).FullName;
    }

    private static void DeleteFolder(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }
}
