using System.Reflection;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Reports;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;

public sealed class MoodleReportBuilderTests
{
    private static readonly Dictionary<string, string> _courses = new() { ["7"] = "Fire safety", ["8"] = "Driving" };

    public static TheoryData<string> Reasons { get; } = [.. typeof(MoodleReasons)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(field => (string)field.GetRawConstantValue())
        .Where(code => code is not (MoodleReasons.TooManyFailures or MoodleReasons.SourceUnreadable))];

    private static readonly MoodleReportText _text = new(new MoodleLedgerText(new PassThroughStringLocalizer<MoodleLedgerText>()), new PassThroughStringLocalizer<MoodleReportText>());

    [Fact]
    public void Build_CountsEveryRowOnce_AndKeepsWorkDoneHereApart()
    {
        // Arrange & Act
        var report = Build(
            Total(MoodleTables.Users, ImportOutcome.Created, 5),
            Total(MoodleTables.Users, ImportOutcome.Matched, 2),
            Total(MoodleTables.Users, ImportOutcome.NotCarried, 1, MoodleReasons.SystemAccount),
            Total(MoodleTables.Users, ImportOutcome.NotCarried, 2, MoodleReasons.NoEmail),
            Total(MoodleTables.Courses, ImportOutcome.Conflict, 1, MoodleReasons.ChangedHere, "7"),
            Total(MoodleTables.CourseModules, ImportOutcome.Failed, 3, MoodleReasons.Error, "7"),
            Total(MoodleLedgerKinds.PublishedCourses, ImportOutcome.Created, 1, group: "7"),
            Total(MoodleLedgerKinds.CourseNotes, ImportOutcome.NotCarried, 4, MoodleReasons.NeedsAttention, "7"));

        // Assert
        Assert.Equal((14, 7, 1, 2, 1, 3), (report.Counts.Total, report.Counts.Carried, report.Counts.Covered, report.Counts.LeftOut, report.Counts.Undecided, report.Counts.Failed));
        Assert.Equal(
            [(MoodleTables.Users, true, 10), (MoodleTables.Courses, true, 1), (MoodleTables.CourseModules, true, 3), (MoodleLedgerKinds.PublishedCourses, false, 1)],
            report.Kinds.Select(kind => (kind.Kind, kind.IsFromMoodle, kind.Counts.Total)));
        Assert.Equal([("Fire safety", 4)], report.Courses.Select(course => (course.Title, course.Counts.Total)));
        Assert.Equal(
            [(MoodleReasons.NeedsAttention, 4), (MoodleReasons.Error, 3), (MoodleReasons.NoEmail, 2), (MoodleReasons.SystemAccount, 1), (MoodleReasons.ChangedHere, 1)],
            report.Reasons.Select(reason => (reason.Code, reason.Count)));
    }

    [Fact]
    public void Build_ListsWhatIsLeftByCourse_AndOpensItAgainWhenThereIsMore()
    {
        // Arrange
        var review = new MoodleReview();
        review.Marks[MoodleTodo.CreateKey(MoodleTables.CourseModules, MoodleReasons.HiddenInMoodle, "7")] = new MoodleReviewMark { Count = 2, UserId = "u" };
        review.Marks[MoodleTodo.CreateKey(MoodleTables.CourseModules, MoodleReasons.HiddenInMoodle, "8")] = new MoodleReviewMark { Count = 2, UserId = "u" };

        // Act
        var report = Build(
            review,
            Total(MoodleTables.CourseModules, ImportOutcome.Created, 1, MoodleReasons.HiddenInMoodle, "7"),
            Total(MoodleTables.CourseModules, ImportOutcome.Unchanged, 1, MoodleReasons.HiddenInMoodle, "7"),
            Total(MoodleTables.CourseModules, ImportOutcome.Created, 3, MoodleReasons.HiddenInMoodle, "8"),
            Total(MoodleTables.Users, ImportOutcome.NotCarried, 1, MoodleReasons.NoEmail),
            Total(MoodleTables.Users, ImportOutcome.NotCarried, 1, MoodleReasons.SystemAccount));

        // Assert
        Assert.Equal([MoodleReasons.NoEmail, MoodleReasons.HiddenInMoodle], report.Todos.Select(todo => todo.Code));
        Assert.Equal([(null, 1, false)], report.Todos[0].Items.Select(item => (item.CourseTitle, item.Count, item.Mark is not null)));
        Assert.Equal([("Driving", 3, false), ("Fire safety", 2, true)], report.Todos[1].Items.Select(item => (item.CourseTitle, item.Count, item.Mark is not null)));
        Assert.False(report.Todos[1].IsDone);
    }

    [Theory]
    [MemberData(nameof(Reasons))]
    public void EveryReason_IsASentenceWithoutNamesOrNumbers(string code)
    {
        // Act
        var sentence = _text.DescribeReason(MoodleTables.QuizAttempts, code);

        // Assert
        Assert.NotEqual(code, sentence);
        Assert.EndsWith(".", sentence, StringComparison.Ordinal);
        Assert.DoesNotContain("''", sentence, StringComparison.Ordinal);
        Assert.DoesNotContain("quiz_attempts", sentence, StringComparison.Ordinal);
        Assert.DoesNotContain("{", sentence, StringComparison.Ordinal);
        Assert.DoesNotContain("  ", sentence, StringComparison.Ordinal);
    }

    private static MoodleReport Build(params ImportLedgerTotal[] totals)
        => Build(null, totals);

    private static MoodleReport Build(MoodleReview review, params ImportLedgerTotal[] totals)
        => new MoodleReportBuilder(_text).Build(totals, _courses, [MoodleTables.Users, MoodleTables.Courses, MoodleTables.CourseModules, MoodleLedgerKinds.PublishedCourses], review);

    private static ImportLedgerTotal Total(string kind, ImportOutcome outcome, long count, string reason = null, string group = null)
        => new() { SourceKind = kind, Outcome = outcome, Count = count, ReasonCode = reason, GroupId = group };
}
