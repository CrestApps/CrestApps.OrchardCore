using System.Globalization;
using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle;

/// <summary>
/// A backup made with people holds every attempt in the quiz's own file. The content import passes over them, so the
/// memory it takes doesn't grow with them.
/// </summary>
public sealed class MoodleLargeBackupTests
{
    private const int Attempts = 200_000;
    private const long Budget = 32L * 1024 * 1024;

    [Fact]
    public async Task ABackupWithTwoHundredThousandAttempts_IsReadWithinAFixedMemoryBudget()
    {
        // Arrange: a backup of the lab, with many more attempts in its quiz.
        using var folder = new TempFolder();
        await using (var file = File.OpenRead(MoodleLabBackups.PathOf("4.5", "FORK-1")))
        {
            var small = await MoodleBackupReader.ExtractAndReadAsync(file, folder.Path, new MoodleBackupLimits(), TestContext.Current.CancellationToken);
            Assert.True(small.Succeeded, small.Error);
        }

        var quiz = Assert.Single(Directory.GetFiles(Path.Combine(folder.Path, "activities"), "quiz.xml", SearchOption.AllDirectories));
        await AddAttemptsAsync(quiz);
        Assert.True(new FileInfo(quiz).Length > 3 * Budget, "The file must be far larger than the budget, or the test proves nothing.");

        // Act
        var before = GC.GetAllocatedBytesForCurrentThread();
        var result = MoodleBackupReader.Read(folder.Path, new MoodleBackupLimits { MaxXmlCharacters = 1_000_000 });
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        // Assert
        Assert.True(result.Succeeded, result.Error + " " + result.ErrorDetail);
        Assert.Equal(6, Assert.Single(result.Backup.Activities, activity => activity.ModuleName == "quiz").Slots.Count);
        Assert.True(allocated < Budget, string.Create(CultureInfo.InvariantCulture, $"Reading took {allocated:N0} bytes, and {Budget:N0} is the most."));
    }

    [Fact]
    public async Task ItsAttempts_AreReadOneByOne()
    {
        // Arrange
        using var folder = new TempFolder();
        await using (var file = File.OpenRead(MoodleLabBackups.PathOf("4.5", "FORK-1")))
        {
            Assert.True(MoodleBackupReader.ExtractAndRead(file, folder.Path, new MoodleBackupLimits(), TestContext.Current.CancellationToken).Succeeded);
        }

        await AddAttemptsAsync(Assert.Single(Directory.GetFiles(Path.Combine(folder.Path, "activities"), "quiz.xml", SearchOption.AllDirectories)));
        await using var source = MoodleBackupRecordSource.Open([folder.Path], new MoodleBackupLimits { MaxXmlCharacters = 1_000_000 }).Source;
        var before = GC.GetTotalMemory(forceFullCollection: true);
        var most = 0L;
        var count = 0;

        // Act
        await foreach (var attempt in source.ReadAsync(MoodleTables.QuizAttempts, TestContext.Current.CancellationToken))
        {
            if (++count % 50_000 == 0)
            {
                most = Math.Max(most, GC.GetTotalMemory(forceFullCollection: true) - before);
            }
        }

        // Assert: what is left after a collection is the row at hand, not the ones before it.
        Assert.Equal(Attempts + 5, count);
        Assert.True(most < Budget, string.Create(CultureInfo.InvariantCulture, $"Reading kept {most:N0} bytes, and {Budget:N0} is the most."));
    }

    private static async Task AddAttemptsAsync(string path)
    {
        var text = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        var at = text.IndexOf("<attempts>", StringComparison.Ordinal) + "<attempts>".Length;

        await using var writer = new StreamWriter(path);
        await writer.WriteAsync(text.AsMemory(0, at), TestContext.Current.CancellationToken);

        for (var id = 1; id <= Attempts; id++)
        {
            await writer.WriteAsync(string.Create(CultureInfo.InvariantCulture, $"<attempt id=\"{1000 + id}\"><userid>{id % 5000}</userid><attemptnum>1</attemptnum><uniqueid>{id}</uniqueid><layout>1,2,0</layout><state>finished</state><timestart>1736597100</timestart><timefinish>1736598000</timefinish><sumgrades>7.00000</sumgrades><question_usage id=\"{id}\"><component>mod_quiz</component><question_attempts><question_attempt id=\"{id}\"><questionid>1</questionid><responsesummary>An answer that takes some room, as answers do.</responsesummary></question_attempt></question_attempts></question_usage></attempt>"));
        }

        await writer.WriteAsync(text.AsMemory(at), TestContext.Current.CancellationToken);
    }
}
