using System.Text.Json;
using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.SitePackages;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle.SitePackages;

public sealed class MoodleSitePackageRecordSourceTests : IDisposable
{
    private readonly TempFolder _folder = new();

    public static TheoryData<string> Versions => MoodleLabBackups.Versions;

    [Theory]
    [MemberData(nameof(Versions))]
    public async Task TheRows_AreThoseOfTheCourseBackups(string version)
    {
        // Arrange: the backups were made with people by the same Moodle, minutes before the tables were read.
        var (_, source) = await MoodleLabSitePackages.OpenAsync(version, _folder.Path);
        await using var package = source;
        using var extracted = new TempFolder();
        var folders = new List<string>();

        foreach (var course in package.Courses)
        {
            var folder = Path.Combine(extracted.Path, course.Id);
            Directory.CreateDirectory(folder);
            await using var archive = File.OpenRead(Path.Combine(_folder.Path, SitePackageFormat.GetCoursePart(course.Id)));
            Assert.True((await MoodleBackupReader.ExtractAndReadAsync(archive, folder, new MoodleBackupLimits(), TestContext.Current.CancellationToken)).Succeeded);
            folders.Add(folder);
        }

        await using var backups = MoodleBackupRecordSource.Open(folders, new MoodleBackupLimits()).Source;
        var differences = new List<string>();

        // Act
        foreach (var table in backups.Tables.Order(StringComparer.Ordinal))
        {
            // Moodle keeps a row for each folder too.
            var expected = (await ReadAsync(backups, table)).Where(row => row.Get("filename") != ".");
            var rows = (await ReadAsync(package, table)).ToDictionary(GetKey, StringComparer.Ordinal);

            foreach (var row in expected)
            {
                if (!rows.TryGetValue(GetKey(row), out var found))
                {
                    differences.Add($"{table} {row.Id} is missing");

                    continue;
                }

                differences.AddRange(row.Values
                    .Where(value => !string.IsNullOrWhiteSpace(value.Value) && value.Key != "lastip" && found.Get(value.Key) != value.Value)
                    .Select(value => $"{table}.{value.Key}: '{value.Value}' is '{found.Get(value.Key)}'"));
            }
        }

        // Assert
        Assert.Equal(backups.SiteKey, package.SiteKey);
        Assert.Equal(backups.WwwRoot, package.WwwRoot);
        Assert.True(differences.Count == 0, string.Join('\n', differences.Distinct(StringComparer.Ordinal)));
    }

    [Theory]
    [MemberData(nameof(Versions))]
    public async Task ThePackage_HasWhatNoCourseBackupHas(string version)
    {
        // Act
        var (manifest, source) = await MoodleLabSitePackages.OpenAsync(version, _folder.Path);
        await using var package = source;

        // Assert
        Assert.Empty(manifest.MissingTables);
        Assert.All(manifest.Tables, table =>
        {
            Assert.Empty(table.Value.UnknownColumns);
            Assert.Empty(table.Value.MissingColumns);
        });
        Assert.All(manifest.Tables.Where(table => package.Tables.Contains(table.Key)), table => Assert.Equal(table.Value.Counted, table.Value.Rows));
        Assert.Equal(14, await package.CountAsync(MoodleTables.Users, TestContext.Current.CancellationToken));
        Assert.NotEmpty(await ReadAsync(package, MoodleTables.CohortMembers));
        Assert.NotEmpty(await ReadAsync(package, MoodleTables.BadgeIssues));
        Assert.NotEmpty(await ReadAsync(package, MoodleTables.Plans));
        Assert.Contains(await ReadAsync(package, MoodleTables.CourseCategories), category => category.GetNumber("parent") > 0);
        Assert.DoesNotContain(MoodleTables.Logs, package.Tables);
        Assert.True(manifest.Tables[MoodleTables.Logs].Counted > 0);
        Assert.All(await ReadAsync(package, MoodleTables.Users), user => Assert.Null(user.Get("password")));
        Assert.All((await ReadAsync(package, MoodleTables.FeedbackCompletions)).Where(reply => reply.GetFlag("anonymous_response")), reply => Assert.Equal("0", reply.Get("userid")));
    }

    [Theory]
    [MemberData(nameof(Versions))]
    public async Task TheCounts_AreThoseMoodleGave(string version)
    {
        // Arrange: the lab counted them with Moodle's own functions. It leaves out the course and the
        // question banks only newer versions have, and counts the front page, which isn't a course.
        var (_, source) = await MoodleLabSitePackages.OpenAsync(version, _folder.Path);
        await using var package = source;
        using var expected = JsonDocument.Parse(await File.ReadAllTextAsync(MoodleLabBackups.ExpectedPath, TestContext.Current.CancellationToken));
        var other = package.Courses.FirstOrDefault(course => course.ShortName == "SUB")?.Id ?? string.Empty;
        var counts = expected.RootElement.GetProperty("rows").EnumerateObject().Where(table => table.Value.ValueKind == JsonValueKind.Number).ToList();

        // Act and assert
        Assert.NotEmpty(counts);

        foreach (var table in counts)
        {
            var rows = (await ReadAsync(package, table.Name)).Where(row => row.Get("modulename") != "qbank");
            var count = rows.Count(row => (table.Name == MoodleTables.Courses ? row.Id : row.Get("course")) != other) + (table.Name == MoodleTables.Courses ? 1 : 0);
            Assert.True(count == table.Value.GetInt32(), $"{table.Name} has {count} rows and Moodle has {table.Value.GetInt32()}.");
        }
    }

    [Fact]
    public async Task AFile_IsFoundAmongTheFilesAndInTheCourses()
    {
        // Arrange
        var (_, source) = await MoodleLabSitePackages.OpenAsync("4.5", _folder.Path);
        await using var package = source;
        var files = await ReadAsync(package, MoodleTables.Files);
        var handedIn = files.First(file => file.Get("component") == "assignsubmission_file");
        var ofACourse = files.First(file => file.Get("component") == "mod_folder");

        // Act and assert
        foreach (var file in (MoodleRecord[])[handedIn, ofACourse])
        {
            await using var content = await package.OpenFileAsync(file.Get("contenthash"), TestContext.Current.CancellationToken);
            Assert.Equal(file.GetNumber("filesize"), content.Length);
        }

        Assert.Null(await package.OpenFileAsync(new string('0', 40), TestContext.Current.CancellationToken));
        Assert.Null(await package.OpenFileAsync("../../manifest", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task OnlyAFewCourses_AreExtractedAtOnce()
    {
        // Arrange
        var (_, source) = await MoodleLabSitePackages.OpenAsync("4.5", _folder.Path);
        var opened = Path.Combine(_folder.Path, "opened");

        // Act
        foreach (var course in source.Courses)
        {
            Assert.True((await source.ReadCourseAsync(course.Id, TestContext.Current.CancellationToken)).Succeeded);
        }

        // Assert
        Assert.Equal(6, source.Courses.Count);
        Assert.Equal(3, Directory.GetDirectories(Directory.GetDirectories(opened).Single()).Length);
        Assert.False((await source.ReadCourseAsync("999", TestContext.Current.CancellationToken)).Succeeded);

        await source.DisposeAsync();
        Assert.Empty(Directory.GetDirectories(opened));
    }

    [Theory]
    [InlineData("records/user.jsonl")]
    [InlineData("courses/2.mbz")]
    public async Task APartThatIsNotThere_IsNamed(string part)
    {
        // Arrange
        var (manifest, source) = await MoodleLabSitePackages.OpenAsync("4.5", _folder.Path);
        await source.DisposeAsync();
        File.Delete(Path.Combine(_folder.Path, part));

        // Act
        var opened = MoodleSitePackageRecordSource.Open(manifest, _folder.Path, [], new MoodleBackupLimits());

        // Assert
        Assert.Equal((SitePackageErrors.PartMissing, part), (opened.Error, opened.ErrorDetail));
    }

    [Theory]
    [InlineData("{\"id\":\"1\"}\n{\"id\":\"2\"")]
    [InlineData("{\"id\":\"1\"}\n{\"firstname\":\"Ada\"}\n")]
    [InlineData("{\"id\":\"1\"}\n{\"id\":\"2\",\"firstname\":{}}\n")]
    [InlineData("{\"id\":\"1\"}\n[]\n")]
    public async Task ARowThatCannotBeRead_IsNamed(string rows)
    {
        // Arrange
        var (_, source) = await MoodleLabSitePackages.OpenAsync("4.5", _folder.Path);
        await using var package = source;
        await File.WriteAllTextAsync(Path.Combine(_folder.Path, "records", "user.jsonl"), rows, TestContext.Current.CancellationToken);

        // Act
        var exception = await Assert.ThrowsAsync<InvalidDataException>(() => ReadAsync(package, MoodleTables.Users));

        // Assert
        Assert.Contains("Row 2", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Ada", exception.Message, StringComparison.Ordinal);
    }

    public void Dispose()
        => _folder.Dispose();

    // A course backup gives the value of a profile field the id of the field.
    private static string GetKey(MoodleRecord row)
        => row.Table == MoodleTables.UserInfoData ? $"{row.Get("userid")} {row.Get("shortname")}" : row.Id;

    private static async Task<List<MoodleRecord>> ReadAsync(IMoodleRecordSource source, string table)
    {
        var rows = new List<MoodleRecord>();

        await foreach (var row in source.ReadAsync(table, TestContext.Current.CancellationToken))
        {
            rows.Add(row);
        }

        return rows;
    }
}
