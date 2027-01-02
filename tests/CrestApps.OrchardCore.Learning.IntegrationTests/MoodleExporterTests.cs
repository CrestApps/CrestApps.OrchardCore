using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using CrestApps.OrchardCore.Learning.Moodle.Core.SitePackages;
using CrestApps.OrchardCore.Learning.Moodle.SitePackages;
using CrestApps.OrchardCore.MoodleExporter;
using CrestApps.OrchardCore.MoodleExporter.Configuration;
using CrestApps.OrchardCore.MoodleExporter.Running;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tests.Learning.Moodle;
using CrestApps.OrchardCore.Tests.Learning.Moodle.SitePackages;
using Npgsql;

namespace CrestApps.OrchardCore.Learning.IntegrationTests;

/// <summary>
/// Exports a Moodle from the database the test lab wrote, with an account that can read and nothing else.
/// </summary>
public sealed class MoodleExporterTests : IAsyncLifetime
{
    private const string Reader = "moodle_exporter_reader";
    private const string Password = "only-reads";

    private readonly string _database = "moodle_exporter_" + Guid.NewGuid().ToString("N")[..12];
    private readonly TempFolder _moodle = new();
    private readonly TempFolder _output = new();
    private NpgsqlConnectionStringBuilder _server;

    public async ValueTask InitializeAsync()
    {
        Assert.SkipUnless(TestDatabase.IsAvailable(TestDatabaseKind.PostgreSql), "No PostgreSQL server is set.");

        _server = new NpgsqlConnectionStringBuilder(TestDatabase.PostgreSqlConnectionString) { Pooling = false };
        await ExecuteAsync(null, $"CREATE DATABASE {_database}");

        await using (var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "moodle-lab", "databases", "4.5-postgres.sql.gz")))
        await using (var unzipped = new GZipStream(file, CompressionMode.Decompress))
        using (var reader = new StreamReader(unzipped))
        {
            await ExecuteAsync(_database, await reader.ReadToEndAsync(TestContext.Current.CancellationToken));
        }

        await ExecuteAsync(_database, $"""
            DO $$ BEGIN CREATE ROLE {Reader} LOGIN PASSWORD '{Password}'; EXCEPTION WHEN duplicate_object OR unique_violation THEN NULL; END $$;
            GRANT USAGE ON SCHEMA public TO {Reader};
            GRANT SELECT ON ALL TABLES IN SCHEMA public TO {Reader};
            """);

        // The files of this Moodle are in the package the lab made of it.
        var (_, source) = await MoodleLabSitePackages.OpenAsync("4.5", Path.Combine(_moodle.Path, "package"));
        await source.DisposeAsync();

        foreach (var path in Directory.GetFiles(Path.Combine(_moodle.Path, "package", "files"), "*", SearchOption.AllDirectories))
        {
            var hash = Path.GetFileName(path);
            Directory.CreateDirectory(Path.Combine(_moodle.Path, "data", "filedir", hash[..2], hash[2..4]));
            File.Copy(path, Path.Combine(_moodle.Path, "data", "filedir", hash[..2], hash[2..4], hash));
        }

        await File.WriteAllTextAsync(
            Path.Combine(_moodle.Path, "config.php"),
            $"""
            <?php
            unset($CFG);
            global $CFG;
            $CFG = new stdClass();
            $CFG->dbtype = 'pgsql';
            $CFG->dbhost = '{_server.Host}';
            $CFG->dbname = '{_database}';
            $CFG->dbuser = '{Reader}';
            $CFG->dbpass = '{Password}';
            $CFG->prefix = 'mdl_';
            $CFG->dboptions = array('dbpersist' => 0, 'dbport' => {_server.Port});
            $CFG->wwwroot = 'http://moodle.lab.test';
            $CFG->dataroot = '{Path.Combine(_moodle.Path, "data")}';
            require_once(__DIR__ . '/lib/setup.php');
            """,
            TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        _moodle.Dispose();
        _output.Dispose();

        if (_server is not null)
        {
            await ExecuteAsync(null, $"DROP DATABASE IF EXISTS {_database} WITH (FORCE)");
        }
    }

    [Fact]
    public async Task ThePackage_HasTheRowsOfTheOneTheLabMade()
    {
        // Act
        var console = new StubConsole();
        Assert.True(await RunAsync(console), console.Text);

        // Assert: the two were made by the same exporter, one inside Moodle's own container and one here.
        using var folder = new TempFolder();
        var manifest = await ExtractAsync(_output.Path, folder.Path);

        foreach (var table in manifest.Tables.Keys.Where(table => manifest.Tables[table].Rows > 0))
        {
            var part = SitePackageFormat.GetRecordsPart(table);
            Assert.Equal(await File.ReadAllLinesAsync(Path.Combine(_moodle.Path, "package", part), TestContext.Current.CancellationToken), await File.ReadAllLinesAsync(Path.Combine(folder.Path, part), TestContext.Current.CancellationToken));
        }

        Assert.Equal(6, Directory.GetFiles(Path.Combine(folder.Path, "courses")).Length);
        Assert.Equal(3, manifest.Files.Count);
        Assert.Empty(Directory.GetDirectories(_output.Path));
    }

    [Fact]
    public async Task APackage_IsTheSameHoweverOftenItWasStopped()
    {
        // Arrange: enough to write that it can be stopped while it writes.
        var files = Directory.GetFiles(Path.Combine(_moodle.Path, "data"), "*", SearchOption.AllDirectories);
        var noise = new byte[24 * 1024 * 1024];
        new Random(7).NextBytes(noise);
        await File.WriteAllBytesAsync(files[0], noise, TestContext.Current.CancellationToken);
        Assert.True(await RunAsync(new StubConsole(), "--volume-size", "1"));

        using var whole = new TempFolder();
        var expected = await ExtractAsync(_output.Path, whole.Path);

        // Act
        using var output = new TempFolder();
        var random = new Random(11);
        var kills = 0;
        int exit;

        do
        {
            using var process = StartExporter(output.Path);

            if (kills < 20)
            {
                if (!process.WaitForExit(random.Next(100, 1_500)))
                {
                    kills++;
                    process.Kill(entireProcessTree: true);
                }
                else if (process.ExitCode == 0)
                {
                    // It was done before its time came. Begin again: every one of the 20 has to hit something.
                    Directory.Delete(output.Path, recursive: true);
                }
            }

            await process.WaitForExitAsync(TestContext.Current.CancellationToken);
            exit = process.ExitCode;

            // Stopped after its last step: the package was finished, and the next one would be another package.
            if (exit != 0 && Directory.Exists(output.Path) && Directory.GetFiles(output.Path, "*" + SitePackageFormat.ManifestExtension).Length > 0)
            {
                Directory.Delete(output.Path, recursive: true);
            }
        }
        while (kills < 20 || exit != 0);

        // Assert
        using var pieces = new TempFolder();
        var manifest = await ExtractAsync(output.Path, pieces.Path);
        Assert.Equal(Hash(whole.Path), Hash(pieces.Path));
        Assert.Equal(expected.Volumes.Count, manifest.Volumes.Count);
        Assert.True(expected.Volumes.Count > 20);
        Assert.Equal(expected.Volumes.Count + 2, Directory.GetFiles(output.Path, "*", SearchOption.AllDirectories).Length);
    }

    [Fact]
    public async Task AnUnknownColumnAMissingTableAndAMissingFile_AreReported()
    {
        // Arrange
        await ExecuteAsync(_database, """
            ALTER TABLE mdl_user ADD COLUMN favouritecolour text;
            ALTER TABLE mdl_groups DROP COLUMN visibility;
            DROP TABLE mdl_competency_plan;
            """);
        var file = Directory.GetFiles(Path.Combine(_moodle.Path, "data"), "*", SearchOption.AllDirectories)[0];
        File.Delete(file);

        // Act
        var console = new StubConsole();
        var isWhole = await RunAsync(console);

        // Assert
        using var folder = new TempFolder();
        var manifest = await ExtractAsync(_output.Path, folder.Path);
        Assert.False(isWhole);
        Assert.Equal(["favouritecolour"], manifest.Tables["user"].UnknownColumns);
        Assert.Equal(["competency_plan"], manifest.MissingTables);
        Assert.True(manifest.Files.Missing > 0);
        Assert.Contains("favouritecolour", console.Text, StringComparison.Ordinal);
        Assert.Contains("isn't in Moodle's files", console.Text, StringComparison.Ordinal);
        Assert.Contains("\"missing\":\"1\"", await File.ReadAllTextAsync(Path.Combine(folder.Path, "records", "files.jsonl"), TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.DoesNotContain("favouritecolour", await File.ReadAllTextAsync(Path.Combine(folder.Path, "records", "user.jsonl"), TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnotherPrefix_Works()
    {
        // Arrange
        await ExecuteAsync(_database, """
            DO $$ DECLARE t text; BEGIN
              FOR t IN SELECT tablename FROM pg_tables WHERE schemaname = 'public' LOOP
                EXECUTE format('ALTER TABLE %I RENAME TO %I', t, 'School' || substr(t, 4));
              END LOOP;
            END $$;
            """);
        var config = Path.Combine(_moodle.Path, "config.php");

        // Act
        var exception = await Assert.ThrowsAsync<ExporterException>(() => RunAsync(new StubConsole()));
        await File.WriteAllTextAsync(config, (await File.ReadAllTextAsync(config, TestContext.Current.CancellationToken)).Replace("'mdl_'", "'School_'", StringComparison.Ordinal), TestContext.Current.CancellationToken);
        var console = new StubConsole();

        // Assert
        Assert.Contains("--db-prefix", exception.Message, StringComparison.Ordinal);
        Assert.Contains("School_", (await ReadFirstTableAsync()), StringComparison.Ordinal);
        Assert.True(await RunAsync(console), console.Text);
    }

    [Fact]
    public async Task WhatIsLeftOut_IsNotInThePackage()
    {
        // Arrange: nobody but Ada was on the site lately.
        await ExecuteAsync(_database, $"""
            UPDATE mdl_user SET lastaccess = 1, lastlogin = 0, currentlogin = 0, timecreated = 1;
            UPDATE mdl_user SET lastaccess = {new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds()} WHERE username = 'ada';
            """);

        // Act
        Assert.True(await RunAsync(new StubConsole(), "--courses", "2", "--active-since", "2026-01-01", "--no-files"));

        // Assert
        using var folder = new TempFolder();
        var manifest = await ExtractAsync(_output.Path, folder.Path);
        Assert.Equal(1, manifest.Tables["user"].Rows);
        Assert.Equal(["2"], manifest.Courses.Select(course => course.Id));
        Assert.Equal(1, manifest.Tables["course"].Rows);
        Assert.Equal(0, manifest.Files.Count);
        Assert.Equal(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), manifest.ActiveSinceUtc);

        foreach (var table in (string[])["quiz_attempts", "user_enrolments", "grade_grades", "course_completions", "role_assignments"])
        {
            var rows = (await File.ReadAllLinesAsync(Path.Combine(folder.Path, "records", table + ".jsonl"), TestContext.Current.CancellationToken))
                .Select(row => System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(row))
                .ToList();
            Assert.NotEmpty(rows);
            Assert.Single(rows.Select(row => row["userid"]).Distinct(StringComparer.Ordinal));
            Assert.All(rows, row => Assert.Equal("2", row.GetValueOrDefault("courseid") ?? row["course"]));
        }
    }

    [Fact]
    public async Task Passwords_GoOnlyIntoAnEncryptedPackage()
    {
        // Arrange
        Assert.Throws<ExporterException>(() => ExporterOptions.Parse(["--output", _output.Path, "--passwords"]));
        var console = new StubConsole("short", "a passphrase of some length");

        // Act: a passphrase that is too short is refused.
        await Assert.ThrowsAsync<ExporterException>(() => RunAsync(console, "--passwords", "--encrypt"));
        Assert.True(await RunAsync(console, "--passwords", "--encrypt"), console.Text);

        // Assert
        using var folder = new TempFolder();
        var manifest = await ExtractAsync(_output.Path, folder.Path, "a passphrase of some length");
        Assert.True(manifest.HasPasswords);
        Assert.Contains("lab.password.hash", await File.ReadAllTextAsync(Path.Combine(folder.Path, "records", "user.jsonl"), TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Empty(Directory.GetDirectories(_output.Path));
        Assert.DoesNotContain("a passphrase", console.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALaterPackage_HasOnlyTheFilesTheEarlierOneHasNot()
    {
        // Arrange
        Assert.True(await RunAsync(new StubConsole()));
        var first = Directory.GetFiles(_output.Path, "*" + SitePackageFormat.ManifestExtension).Single();
        var content = "something handed in later"u8.ToArray();
#pragma warning disable CA5350
        var hash = Convert.ToHexStringLower(SHA1.HashData(content));
#pragma warning restore CA5350
        var folder = Path.Combine(_moodle.Path, "data", "filedir", hash[..2], hash[2..4]);
        Directory.CreateDirectory(folder);
        await File.WriteAllBytesAsync(Path.Combine(folder, hash), content, TestContext.Current.CancellationToken);
        await ExecuteAsync(_database, $"""
            INSERT INTO mdl_files (id, contenthash, pathnamehash, contextid, component, filearea, itemid, filepath, filename, userid, filesize, mimetype, status, timecreated, timemodified, sortorder)
            SELECT 90001, '{hash}', 'later', contextid, component, filearea, itemid, filepath, 'later.txt', userid, {content.Length}, 'text/plain', 0, timecreated, timemodified, 0
            FROM mdl_files WHERE component = 'assignsubmission_file' AND filename <> '.' LIMIT 1
            """);

        // Act
        using var later = new TempFolder();
        Assert.True(await RunAsync(new StubConsole(), "--output", later.Path, "--after", first, "--no-backups"));

        // Assert
        using var extracted = new TempFolder();
        var manifest = await ExtractAsync(later.Path, extracted.Path);
        Assert.Equal([Path.GetFileName(first)[..^SitePackageFormat.ManifestExtension.Length]], manifest.BasedOn);
        Assert.Equal((1, 3), (manifest.Files.Count, manifest.Files.Earlier));
        Assert.Equal([hash], Directory.GetFiles(Path.Combine(extracted.Path, "files"), "*", SearchOption.AllDirectories).Select(Path.GetFileName));
        Assert.Empty(manifest.Courses);
        Assert.Equal(4, (await File.ReadAllLinesAsync(Directory.GetFiles(later.Path, "*" + EarlierPackage.ListExtension).Single(), TestContext.Current.CancellationToken)).Length);
    }

    [Fact]
    public async Task APreview_MakesNothing()
    {
        // Act
        var console = new StubConsole();
        Assert.True(await RunAsync(console, "--preview"));

        // Assert
        Assert.Contains("14 people", console.Text, StringComparison.Ordinal);
        Assert.Contains("6 courses", console.Text, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFileSystemEntries(_output.Path));
    }

    private async Task<bool> RunAsync(StubConsole console, params string[] arguments)
    {
        var usual = GetArguments(_output.Path).ToList();

        if (arguments.Contains("--no-backups"))
        {
            usual.RemoveRange(usual.IndexOf("--backups"), 2);
        }

        var options = ExporterOptions.Parse([.. usual, .. arguments]);

        return await new ExportRunner(options, console, TimeProvider.System).RunAsync(TestContext.Current.CancellationToken);
    }

    private string[] GetArguments(string output)
        => ["--moodle", _moodle.Path, "--output", output, "--backups", Path.Combine(_moodle.Path, "package", "courses"), "--yes"];

    private Process StartExporter(string output)
    {
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, UseShellExecute = false };

        foreach (var argument in (IEnumerable<string>)[typeof(ExportRunner).Assembly.Location, .. GetArguments(output), "--volume-size", "1"])
        {
            start.ArgumentList.Add(argument);
        }

        var process = Process.Start(start);
        process.BeginOutputReadLine();

        return process;
    }

    private static async Task<SitePackageManifest> ExtractAsync(string package, string folder, string passphrase = null)
    {
        await using var stream = File.OpenRead(Directory.GetFiles(package, "*" + SitePackageFormat.ManifestExtension).Single());
        var manifest = (await SitePackageReader.ReadManifestAsync(stream, TestContext.Current.CancellationToken)).Manifest;
        var key = passphrase is null ? null : SitePackageKey.Open(manifest.Encryption, passphrase);

        Assert.Equal(default, MoodleSitePackageArchive.Extract(manifest, key, volume => File.OpenRead(Path.Combine(package, volume.Name)), folder, new MoodleSitePackageLimits(), cancellationToken: TestContext.Current.CancellationToken));

        return manifest;
    }

    private static string[] Hash(string folder)
        => [.. Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
            .Select(path => $"{Path.GetRelativePath(folder, path)} {Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)))}")
            .Order(StringComparer.Ordinal)];

    private async Task<string> ReadFirstTableAsync()
    {
        await using var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(_server.ConnectionString) { Database = _database }.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand("SELECT min(tablename) FROM pg_tables WHERE schemaname = 'public'", connection);

        return Convert.ToString(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), CultureInfo.InvariantCulture);
    }

    private async Task ExecuteAsync(string database, string sql)
    {
        await using var connection = new NpgsqlConnection(database is null ? _server.ConnectionString : new NpgsqlConnectionStringBuilder(_server.ConnectionString) { Database = database }.ConnectionString);
        await connection.OpenAsync(CancellationToken.None);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(CancellationToken.None);
    }

    private sealed class StubConsole(params string[] answers) : IExporterConsole
    {
        private readonly Queue<string> _answers = new(answers);
        private readonly List<string> _lines = [];

        public string Text => string.Join('\n', _lines);

        public bool CanAsk => _answers.Count > 0;

        public void Write(string text)
            => _lines.Add(text);

        public string Ask(string question, bool isSecret = false)
            => _answers.Dequeue();
    }
}
