using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.CoursePackages;
using CrestApps.OrchardCore.Learning.Packages;
using CrestApps.OrchardCore.Learning.Packages.Models;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;

/// <summary>
/// What packages wrote down in Moodle becomes the state a package has here, by the rules of its standard.
/// </summary>
public sealed class MoodlePackageStatesTests
{
    private int _id;

    [Fact]
    public async Task AnOpenAttempt_KeepsItsPlace_ItsAnswers_AndItsTime()
    {
        // Arrange
        var source = Source("SCORM_1.2", "1");
        Track(source, "1", "9", "cmi.core.lesson_status", "incomplete");
        Track(source, "1", "9", "cmi.suspend_data", "page=3");
        Track(source, "1", "9", "cmi.core.total_time", "00:04:00");
        Track(source, "1", "9", "cmi.interactions_1.id", "q2");
        Track(source, "1", "9", "cmi.interactions_0.student_response", "b");
        Track(source, "1", "9", "cmi.interactions_0.id", "q1");
        Track(source, "1", "9", "cmi.interactions_0.result", "nonsense");

        // Act
        var (state, continuation) = await BuildAsync(source, Scorm12());

        // Assert
        Assert.Equal(MoodlePackageContinuation.GoesOn, continuation);
        Assert.Equal(("suspend", "page=3", "00:04:00"), (state.Cmi.Exit, state.Cmi.SuspendData, state.Cmi.TotalTime));
        Assert.Equal(["q1 b ", "q2  "], state.Cmi.Interactions.Select(answer => $"{answer.Id} {answer.StudentResponse} {answer.Result}"));
        Assert.Null(state.LastFinishedUtc);
    }

    [Fact]
    public async Task AnOpenAttemptOnAnotherPackage_BeginsAnew()
    {
        // Arrange
        var source = Source("SCORM_1.2", "1");
        Track(source, "1", "9", "cmi.core.lesson_status", "incomplete");
        Track(source, "1", "9", "cmi.suspend_data", "page=3");
        var part = Scorm12();
        part.ManifestIdentifier = "ANOTHER";

        // Act
        var (state, continuation) = await BuildAsync(source, part);

        // Assert
        Assert.Equal(MoodlePackageContinuation.BeginsAnew, continuation);
        Assert.Equal((string.Empty, string.Empty), (state.Cmi.Exit, state.Cmi.SuspendData));
    }

    [Fact]
    public async Task ThePointsOfAnAttempt_AreScaledByWhatThePackageSaysIsTheMost()
    {
        // Arrange: a raw score may be over 100 when its most is.
        var source = Source("SCORM_1.2", "1");
        Track(source, "3", "9", "cmi.core.score.raw", "150");
        Track(source, "3", "9", "cmi.core.score.max", "200");
        Track(source, "3", "9", "cmi.core.lesson_status", "passed");
        Track(source, "1", "9", "cmi.core.score.raw", "20");
        Track(source, "1", "9", "cmi.suspend_data", "gone");

        // Act
        var (state, _) = await BuildAsync(source, Scorm12());

        // Assert: the numbers close up, as Moodle counts the attempts and not their numbers.
        Assert.Equal(["1: 20  False", "2: 75 True True"], state.AttemptScores.Select(Describe));
        Assert.Equal((2, 2), (state.Attempts, state.Sessions));
        Assert.Equal(string.Empty, state.Cmi.SuspendData);
    }

    [Fact]
    public async Task AScorm2004Attempt_KeepsBothOfItsStatuses()
    {
        // Arrange
        var source = Source("SCORM_1.3", "1");
        Track(source, "1", "9", "cmi.completion_status", "completed");
        Track(source, "1", "9", "cmi.success_status", "failed");
        Track(source, "1", "9", "cmi.score.scaled", "0.45");
        Track(source, "1", "9", "cmi.total_time", "PT1H2M3S");
        Track(source, "1", "9", "cmi.interactions.0.type", "choice");
        Track(source, "1", "9", "cmi.interactions.0.learner_response", "a");
        Track(source, "1", "9", "cmi.interactions.0.id", "q1");
        var part = Scorm12();
        part.Standard = PackagesConstants.Standards.Scorm2004FourthEdition;

        // Act
        var (state, continuation) = await BuildAsync(source, part);

        // Assert
        Assert.Equal(MoodlePackageContinuation.Finished, continuation);
        Assert.Equal(["1: 45 False True"], state.AttemptScores.Select(Describe));
        Assert.Equal(("completed", "failed", "PT1H2M3S"), (state.Cmi2004.CompletionStatus, state.Cmi2004.SuccessStatus, state.Cmi2004.TotalTime));
        Assert.Equal(["q1 choice a"], state.Cmi2004.Interactions.Select(answer => $"{answer.Id} {answer.Type} {answer.LearnerResponse}"));
    }

    [Theory]
    [InlineData("0", 50)]
    [InlineData("1", 80)]
    [InlineData("2", 60)]
    [InlineData("3", 100)]
    public async Task APackageOfSeveralParts_IsScoredAsMoodleDoes(string gradeMethod, int expected)
    {
        // Arrange
        var source = Source("SCORM_1.2", gradeMethod);
        source.Add(MoodleTables.PackageScos, "10", ("scorm", "3"), ("scormtype", "sco"), ("identifier", "ITEM-2"), ("manifest", "M"));
        Track(source, "1", "9", "cmi.core.lesson_status", "completed");
        Track(source, "1", "9", "cmi.core.score.raw", "40");
        Track(source, "1", "10", "cmi.core.lesson_status", "incomplete");
        Track(source, "1", "10", "cmi.core.score.raw", "80");

        // Act
        var (state, _) = await BuildAsync(source, Scorm12());

        // Assert
        var attempt = Assert.Single(state.AttemptScores);
        Assert.Equal((expected, false), (attempt.Score, attempt.Completed));
        Assert.Equal("completed", state.Cmi.LessonStatus);
    }

    [Fact]
    public async Task EachPerson_HasOneRecordForEachPackage()
    {
        // Arrange
        var source = Source("SCORM_1.2", "1");
        Track(source, "1", "9", "cmi.core.lesson_status", "passed", userId: "7");
        Track(source, "1", "9", "cmi.core.lesson_status", "passed", userId: "8");
        Track(source, "2", "9", "cmi.core.lesson_status", "failed", userId: "7");
        Track(source, "1", "9", "cmi.core.lesson_status", "failed", userId: "7", moduleId: "41", packageId: "4");

        // Act
        var records = await ReadAsync(source);

        // Assert
        Assert.Equal(["3-7: 2", "3-8: 1", "4-7: 1"], records.Select(record => $"{record.Id}: {record.Children.Count}"));
    }

    private static string Describe(PackageAttemptScore attempt)
        => $"{attempt.Number}: {attempt.Score:0.##} {attempt.Passed} {attempt.Completed}";

    private static LearningPackagePart Scorm12()
        => new() { Standard = PackagesConstants.Standards.Scorm12, ManifestIdentifier = "M", LaunchItemIdentifier = "ITEM-1", PackageFileId = "file", Title = "Load limits" };

    private static StubRecordSource Source(string version, string gradeMethod)
        => new StubRecordSource()
            .Add(MoodleTables.Packages, "3", ("coursemoduleid", "40"), ("version", version), ("grademethod", gradeMethod), ("launch", "9"))
            .Add(MoodleTables.PackageScos, "8", ("scorm", "3"), ("scormtype", ""), ("identifier", "ORG"), ("manifest", "M"))
            .Add(MoodleTables.PackageScos, "9", ("scorm", "3"), ("scormtype", "sco"), ("identifier", "ITEM-1"), ("manifest", "M"));

    private void Track(StubRecordSource source, string attempt, string scoId, string element, string value, string userId = "7", string moduleId = "40", string packageId = "3")
        => source.Add(MoodleTables.PackageTracks, $"{++_id}", ("scormid", packageId), ("scoid", scoId), ("coursemoduleid", moduleId), ("userid", userId), ("attempt", attempt), ("element", element), ("value", value), ("timemodified", $"{1000 + _id}"));

    private static async Task<(PackageRuntimeState State, MoodlePackageContinuation Continuation)> BuildAsync(StubRecordSource source, LearningPackagePart part)
        => MoodlePackageStates.Build(Assert.Single(await ReadAsync(source)), (await MoodlePackageTracks.GetPackagesAsync(source))["40"], part);

    private static async Task<List<MoodleRecord>> ReadAsync(StubRecordSource source)
    {
        var records = new List<MoodleRecord>();

        await foreach (var record in MoodlePackageTracks.ReadAsync(source, TestContext.Current.CancellationToken))
        {
            records.Add(record);
        }

        return records;
    }
}
