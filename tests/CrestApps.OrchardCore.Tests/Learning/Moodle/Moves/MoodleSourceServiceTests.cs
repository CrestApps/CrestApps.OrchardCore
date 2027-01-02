using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;

/// <summary>
/// The backups of a source, and the questions about them.
/// </summary>
public sealed class MoodleSourceServiceTests
{
    [Fact]
    public async Task Backups_AreAddedAndSayWhatIsInThem()
    {
        // Arrange
        await using var harness = await MoodleMoveHarness.CreateAsync();

        // Act
        var id = await harness.AddSourceAsync("FIRE", "FORK-1");
        var source = await FindAsync(harness, id);

        // Assert
        Assert.Equal(2, source.Files.Count);
        Assert.Equal(source.WwwRoot, source.Title);
        Assert.StartsWith("4.5", source.Release, StringComparison.Ordinal);
        Assert.StartsWith("Moodle/", source.GetSourceSystem(), StringComparison.Ordinal);
        Assert.Equal(["FIRE", "FORK-1"], source.Files.Select(file => file.Course.ShortName));
        Assert.All(source.Files, file => Assert.Equal(MoodleCoursePeople.Included, file.Course.People));
    }

    [Fact]
    public async Task ABackup_IsRefused_WhenItIsNoneOrTheSameOrOfAnotherSite()
    {
        // Arrange
        await using var harness = await MoodleMoveHarness.CreateAsync();
        var id = await harness.AddSourceAsync("FIRE");
        using var folder = new TempFolder();
        var text = Path.Combine(folder.Path, "notes.mbz");
        await File.WriteAllTextAsync(text, "Not a backup.", TestContext.Current.CancellationToken);
        var other = Path.Combine(folder.Path, "other.mbz");
        await File.WriteAllBytesAsync(other, new MoodleBackupBuilder(3, "Another site").BuildZip(), TestContext.Current.CancellationToken);

        // Act
        var none = await harness.AddFileAsync(id, text);
        var same = await harness.AddFileAsync(id, MoodleLabBackups.PathOf("4.5", "FIRE"));
        var elsewhere = await harness.AddFileAsync(id, other);

        // Assert
        Assert.Equal(MoodleBackupErrors.NotAnArchive, none.Error);
        Assert.Equal((MoodleSourceErrors.AlreadyAdded, "FIRE.mbz"), (same.Error, same.ErrorDetail));
        Assert.Equal(MoodleBackupErrors.SeveralSites, elsewhere.Error);
        Assert.Single((await FindAsync(harness, id)).Files);
    }

    [Fact]
    public async Task ABackup_IsRemoved_WithItsFile_AndTheSourceIsReadAgainFromItsFiles()
    {
        // Arrange
        await using var harness = await MoodleMoveHarness.CreateAsync();
        var id = await harness.AddSourceAsync("FIRE", "VAN");
        var source = await FindAsync(harness, id);

        // Act
        var removed = await harness.RunAsync(services => services.GetRequiredService<IMoodleSourceService>().RemoveFileAsync(id, source.Files[0].Id, TestContext.Current.CancellationToken));
        var courses = await harness.RunAsync(async services =>
        {
            // Another server has nothing extracted yet.
            var workspaces = services.GetRequiredService<MoodleSourceWorkspaces>();
            workspaces.Remove(id);

            var opened = await workspaces.OpenAsync(await services.GetRequiredService<IMoodleSourceStore>().FindByIdAsync(id, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);

            return opened.Source.Courses;
        });

        // Assert
        Assert.True(removed.Succeeded);
        Assert.Equal(["VAN"], courses.Select(course => course.ShortName));
    }

    [Fact]
    public async Task ExtractedBackups_AreDeleted_WhenNothingReadsThem()
    {
        // Arrange
        await using var harness = await MoodleMoveHarness.CreateAsync();
        harness.Clock.UtcNow = DateTime.UtcNow;
        var id = await harness.AddSourceAsync("FIRE");

        // Act
        var (kept, purged) = await harness.RunAsync(async services =>
        {
            var workspaces = services.GetRequiredService<MoodleSourceWorkspaces>();
            var source = await services.GetRequiredService<IMoodleSourceStore>().FindByIdAsync(id, TestContext.Current.CancellationToken);
            await workspaces.OpenAsync(source, TestContext.Current.CancellationToken);

            workspaces.Purge();
            var before = workspaces.Inspect(id, source.Files[0].Id).Error;
            harness.Clock.UtcNow = harness.Clock.UtcNow.AddHours(3);
            workspaces.Purge();

            return (before, workspaces.Inspect(id, source.Files[0].Id).Error);
        });

        // Assert
        Assert.Null(kept);
        Assert.Equal(MoodleBackupErrors.NoBackupFile, purged);
    }

    [Fact]
    public async Task AQuestionWithoutAnAnswer_StopsTheRun_AndNotTheDryRun()
    {
        // Arrange
        await using var harness = await MoodleMoveHarness.CreateAsync(configure: services => services.AddMoodleMappingSection<StubSection>());
        var id = await harness.AddSourceAsync("FIRE");
        var site = (await FindAsync(harness, id)).SiteKey;

        // Act
        var dry = await harness.StartAsync(id, isDryRun: true);
        await harness.WorkAsync();
        var refused = await harness.StartAsync(id);
        var first = await SaveAsync(harness, site, new() { ["needed"] = "a", ["gone"] = "x" });
        var same = await SaveAsync(harness, site, new() { ["needed"] = "a" });
        var second = await SaveAsync(harness, site, new() { ["proposed"] = "b" });
        var started = await harness.StartAsync(id);

        // Assert
        Assert.True(dry.Succeeded);
        Assert.Equal((MoodleRunErrors.Unanswered, "1"), (refused.Error, refused.ErrorDetail));
        Assert.Equal((1, 1, 2), (first.Version, same.Version, second.Version));

        var work = await harness.FindWorkAsync(started.Run.ItemId);
        Assert.Equal(2, work.MappingVersion);
        Assert.Equal(("a", "b", "x"), (work.Answers.Get("needed"), work.Answers.Get("proposed"), work.Answers.Get("gone")));
        Assert.Equal("a", (await harness.FindWorkAsync(dry.Run.ItemId)).Answers.Get("proposed"));
    }

    [Fact]
    public async Task ASourceWithoutBackups_IsNotRun()
    {
        // Arrange
        await using var harness = await MoodleMoveHarness.CreateAsync();

        // Act
        var started = await harness.StartAsync(await harness.AddSourceAsync());

        // Assert
        Assert.Equal(MoodleRunErrors.EmptySource, started.Error);
    }

    [Fact]
    public async Task AComparison_NeedsARun_AndTheBackupsItRead()
    {
        // Arrange
        await using var harness = await MoodleMoveHarness.CreateAsync();
        var source = await harness.AddSourceAsync("FIRE");

        // Act
        var beforeARun = await CompareAsync(harness, source);
        await harness.StartAsync(source);
        await harness.WorkAsync();
        harness.Clock.UtcNow = harness.Clock.UtcNow.AddMinutes(5);
        Assert.True((await harness.AddFileAsync(source, MoodleLabBackups.PathOf("4.5", "VAN"))).Succeeded);
        var withOtherBackups = await CompareAsync(harness, source);
        harness.Clock.UtcNow = harness.Clock.UtcNow.AddMinutes(5);
        await harness.StartAsync(source);
        await harness.WorkAsync();
        var afterARun = await CompareAsync(harness, source);
        var atTheSameTime = await CompareAsync(harness, source);

        // Assert
        Assert.Equal(MoodleRunErrors.NothingMoved, beforeARun.Error);
        Assert.Equal(MoodleRunErrors.SourceChanged, withOtherBackups.Error);
        Assert.True(afterARun.Succeeded);
        Assert.Equal(MoodleRunErrors.AnotherRun, atTheSameTime.Error);
    }

    private static Task<MoodleRunResult> CompareAsync(MoodleMoveHarness harness, string source)
        => harness.ChangeAsync(service => service.StartComparisonAsync(source, "admin", TestContext.Current.CancellationToken));

    private static Task<MoodleSource> FindAsync(MoodleMoveHarness harness, string id)
        => harness.RunAsync(async services => await services.GetRequiredService<IMoodleSourceStore>().FindByIdAsync(id, TestContext.Current.CancellationToken));

    private static Task<MoodleMapping> SaveAsync(MoodleMoveHarness harness, string site, Dictionary<string, string> answers)
        => harness.RunAsync(services => services.GetRequiredService<IMoodleMappingService>().SaveAsync(site, answers, "admin", TestContext.Current.CancellationToken));

    private sealed class StubSection : IMoodleMappingSection
    {
        public string Name => "stub";

        public LocalizationSource Title => LocalizationSource.Create<StubSection>("Stub");

        public LocalizedString Description => new("Stub", "Stub");

        public int Order => 1;

        public Task<IReadOnlyList<MoodleMappingQuestion>> GetQuestionsAsync(IMoodleRecordSource source, CancellationToken cancellationToken = default)
        {
            MoodleMappingOption[] options = [new("a", "A"), new("b", "B")];

            return Task.FromResult<IReadOnlyList<MoodleMappingQuestion>>(
            [
                new("needed", "Needed") { Options = options },
                new("proposed", "Proposed") { Options = options, Suggestion = "a" },
            ]);
        }
    }
}
