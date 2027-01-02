using CrestApps.OrchardCore.Learning.Coursework.Models;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Coursework;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;

/// <summary>
/// Submitted work of Moodle: which attempt counts, what a grade is here, and the work of teams.
/// </summary>
public sealed class MoodleSubmissionsTests
{
    private const string Due = "1000000";

    [Fact]
    public async Task OfSeveralAttempts_TheLastOneHandedInCounts_AndTheGradeOfAnEarlierOneStays()
    {
        // Arrange
        var source = Assignment(("grade", "50"))
            .Add(MoodleTables.Submissions, "1", Work("7", "0", "submitted"))
            .Add(MoodleTables.Submissions, "2", Work("7", "1", "submitted"))
            .Add(MoodleTables.SubmissionGrades, "1", Graded("7", "0", "20.00000"));

        // Act
        var contents = await BuildAsync(source, MoodleSubmissionWork.ReadAsync);

        // Assert
        var (first, second) = (contents["1"].Submission, contents["2"].Submission);
        Assert.Equal((1, false, SubmissionStatus.Returned, null), (first.Attempt, first.Current, first.Status, first.Score));
        var kept = Assert.Single(first.History);
        Assert.Equal((40m, 20m, 50m, "grader-here"), (kept.Score, kept.Points, kept.MaxPoints, kept.GraderId));
        Assert.Equal((2, true, SubmissionStatus.Submitted), (second.Attempt, second.Current, second.Status));
    }

    [Fact]
    public async Task AnEmptyAttemptTheGraderOpened_AsksForTheEarlierWorkOnceMore()
    {
        // Arrange
        var source = Assignment()
            .Add(MoodleTables.Submissions, "1", Work("7", "0", "submitted"))
            .Add(MoodleTables.Submissions, "2", Work("7", "1", "reopened"))
            .Add(MoodleTables.SubmissionGrades, "1", Graded("7", "0", "30.00000"));

        // Act
        var works = await ReadAsync(source, MoodleSubmissionWork.ReadAsync);
        var earlier = (await BuildAsync(source, MoodleSubmissionWork.ReadAsync))["1"].Submission;

        // Assert
        Assert.Equal([true, false], works.Select(MoodleSubmissionWork.IsKept));
        Assert.Equal((true, SubmissionStatus.Returned, 30m), (earlier.Current, earlier.Status, Assert.Single(earlier.History).Score));
    }

    [Fact]
    public async Task ADraft_IsNotKept_UnlessAGraderGradedIt()
    {
        // Arrange
        var source = Assignment()
            .Add(MoodleTables.Submissions, "1", Work("7", "0", "draft"))
            .Add(MoodleTables.Submissions, "2", Work("8", "0", "draft"))
            .Add(MoodleTables.Submissions, "3", Work("9", "0", "draft"))
            .Add(MoodleTables.SubmissionTexts, "2", ("coursemoduleid", "3"), ("submission", "2"), ("onlinetext", "<p>Half</p>"))
            .Add(MoodleTables.SubmissionGrades, "1", Graded("7", "0", "-1.00000"))
            .Add(MoodleTables.SubmissionGrades, "3", Graded("9", "0", "70.00000"));

        // Act
        var works = await ReadAsync(source, MoodleSubmissionWork.ReadAsync);

        // Assert
        Assert.Equal(["False False", "False True", "True False"], works.Select(work => $"{MoodleSubmissionWork.IsKept(work)} {MoodleSubmissionWork.HasContent(work)}"));
    }

    [Theory]
    [InlineData("-4", "3.00000", "0", 100, null)]
    [InlineData("-4", "1.00000", "0", 0, null)]
    [InlineData("80", "60.00000", "0", 75, 60)]
    [InlineData("80", "60.00000", "20.00000", 62.5, 60)]
    public async Task AGrade_IsAPercentage_OfPointsOrOfAScale_WithThePenaltyTheGradebookTook(string most, string points, string penalty, double score, int? kept)
    {
        // Arrange: a scale with three words, and the gradebook says 50 of 80 for a grade with a penalty.
        var source = Assignment(("grade", most))
            .Add(MoodleTables.Submissions, "1", Work("7", "0", "submitted"))
            .Add(MoodleTables.SubmissionGrades, "1", [.. Graded("7", "0", points), ("penalty", penalty)])
            .Add(MoodleTables.GradeItems, "5", ("itemmodule", "assign"), ("coursemoduleid", "3"), ("itemnumber", "0"), ("grademax", most == "-4" ? "3.00000" : most))
            .Add(MoodleTables.Grades, "1", ("itemid", "5"), ("userid", "7"), ("finalgrade", "50.00000"));

        // Act
        var submission = (await BuildAsync(source, MoodleSubmissionWork.ReadAsync))["1"].Submission;

        // Assert
        Assert.Equal((SubmissionStatus.Graded, (decimal?)score, (decimal?)kept), (submission.Status, submission.Score, submission.Points));
        Assert.Equal(penalty == "0" ? 0 : 16.67m, submission.LatePenaltyPercent);
    }

    [Fact]
    public async Task AGradeThatWasNotReleased_IsNotGiven_AndNeitherIsItsFeedback()
    {
        // Arrange
        var source = Assignment(("markingworkflow", "1"))
            .Add(MoodleTables.Submissions, "1", Work("7", "0", "submitted"))
            .Add(MoodleTables.Submissions, "2", Work("8", "0", "submitted"))
            .Add(MoodleTables.SubmissionGrades, "1", Graded("7", "0", "60.00000"))
            .Add(MoodleTables.SubmissionGrades, "2", Graded("8", "0", "61.00000"))
            .Add(MoodleTables.SubmissionFeedback, "1", ("coursemoduleid", "3"), ("grade", "1"), ("commenttext", "<p>Secret</p>"))
            .Add(MoodleTables.SubmissionFlags, "1", ("coursemoduleid", "3"), ("userid", "7"), ("workflowstate", "inreview"))
            .Add(MoodleTables.SubmissionFlags, "2", ("coursemoduleid", "3"), ("userid", "8"), ("workflowstate", "released"));

        // Act
        var contents = await BuildAsync(source, MoodleSubmissionWork.ReadAsync);

        // Assert
        var held = contents["1"];
        Assert.Equal((SubmissionStatus.Submitted, null, null), (held.Submission.Status, held.Submission.Score, held.Submission.Feedback));
        Assert.Equal((MoodleReasons.GradeNotReleased, "60"), (held.Reason.Code, Assert.Single(held.Reason.Values)));
        Assert.Equal((SubmissionStatus.Graded, 61m), (contents["2"].Submission.Status, contents["2"].Submission.Score));
    }

    [Fact]
    public async Task LateWork_IsLateForThePersonWhoHadNoLongerTime()
    {
        // Arrange: both hand in a day and a half after the due date. One had two more days.
        var source = Assignment()
            .Add(MoodleTables.Submissions, "1", Work("7", "0", "submitted", "1129600"))
            .Add(MoodleTables.Submissions, "2", Work("8", "0", "submitted", "1129600"))
            .Add(MoodleTables.SubmissionTexts, "1", ("coursemoduleid", "3"), ("submission", "1"), ("onlinetext", "<p>One</p><p>Two</p>"))
            .Add(MoodleTables.SubmissionTexts, "2", ("coursemoduleid", "3"), ("submission", "2"), ("onlinetext", "x"))
            .Add(MoodleTables.SubmissionFlags, "1", ("coursemoduleid", "3"), ("userid", "8"), ("extensionduedate", "1172800"));

        // Act
        var contents = await BuildAsync(source, MoodleSubmissionWork.ReadAsync);

        // Assert
        Assert.Equal((true, 2, "One\nTwo"), (contents["1"].Submission.Late, contents["1"].Submission.DaysLate, contents["1"].Submission.Text));
        Assert.Equal((false, 0), (contents["2"].Submission.Late, contents["2"].Submission.DaysLate));
    }

    [Fact]
    public async Task TheWorkOfATeam_IsThatOfEachMember_WithTheirOwnGrade()
    {
        // Arrange: a team of two, and somebody who is in no team.
        var source = Assignment(("teamsubmission", "1"))
            .Add(MoodleTables.Submissions, "1", Work("0", "0", "submitted", group: "4"))
            .Add(MoodleTables.Submissions, "2", Work("7", "0", "submitted"))
            .Add(MoodleTables.Submissions, "3", Work("9", "0", "submitted"))
            .Add(MoodleTables.Submissions, "4", Work("0", "0", "submitted"))
            .Add(MoodleTables.SubmissionGrades, "1", Graded("7", "0", "80.00000"))
            .Add(MoodleTables.SubmissionGrades, "2", Graded("8", "0", "60.00000"))
            .Add(MoodleTables.GroupMembers, "1", ("groupid", "4"), ("userid", "7"))
            .Add(MoodleTables.GroupMembers, "2", ("groupid", "4"), ("userid", "8"))
            .Add(MoodleTables.Files, "1", File("assignsubmission_file", "submission_files", "1", "report.pdf"));

        // Act
        var works = await ReadAsync(source, MoodleSubmissionWork.ReadTeamsAsync);
        var contents = await BuildAsync(source, MoodleSubmissionWork.ReadTeamsAsync);
        var grades = await ReadAsync(source, MoodleSubmissionWork.ReadGradesAsync);

        // Assert
        Assert.Equal(["1-7 7", "1-8 8", "4-9 9"], works.Select(work => $"{work.Id} {work.Get("userid")}"));
        Assert.Equal([80m, 60m, null], works.Select(work => contents[work.Id].Submission.Score));
        Assert.Equal([1, 1, 0], works.Select(work => contents[work.Id].Work.Count));
        Assert.Equal(["assign_team_work 1-7", "assign_team_work 1-8"], grades.Select(grade => $"{grade.Get(MoodleSubmissionWork.WorkKind)} {grade.Get(MoodleSubmissionWork.WorkId)}"));
    }

    [Fact]
    public async Task AGradeForNothingHandedIn_IsASignOff_WithItsFeedback()
    {
        // Arrange
        var source = Assignment()
            .Add(MoodleTables.Submissions, "1", Work("7", "0", "submitted"))
            .Add(MoodleTables.SubmissionGrades, "1", Graded("7", "0", "80.00000"))
            .Add(MoodleTables.SubmissionGrades, "2", Graded("8", "0", "60.00000"))
            .Add(MoodleTables.SubmissionFeedback, "2", ("coursemoduleid", "3"), ("grade", "2"), ("commenttext", "<p>Seen.</p>"))
            .Add(MoodleTables.Files, "1", File("assignfeedback_file", "feedback_files", "2", "marked.txt", "/notes/"))
            .Add(MoodleTables.Files, "2", File("assignfeedback_file", "feedback_files", "2", "."));

        // Act
        var grades = await ReadAsync(source, MoodleSubmissionWork.ReadGradesAsync);
        var alone = (await BuildAsync(source, MoodleSubmissionWork.ReadGradesAsync))["2"];

        // Assert
        Assert.Equal(["assign_submission 1", " "], grades.Select(grade => $"{grade.Get(MoodleSubmissionWork.WorkKind)} {grade.Get(MoodleSubmissionWork.WorkId)}"));
        Assert.Equal((true, true, 60m, "Seen."), (alone.Submission.SignOff, alone.Submission.Current, alone.Submission.Score, alone.Submission.Feedback));
        Assert.Equal("notes - marked.txt", MoodleSubmissions.GetFileName(Assert.Single(alone.Feedback)));
    }

    [Fact]
    public async Task FeedbackOnAnAssignmentWithoutGrades_IsGiven_WithNoScore()
    {
        // Arrange
        var source = Assignment(("grade", "0"))
            .Add(MoodleTables.Submissions, "1", Work("7", "0", "submitted"))
            .Add(MoodleTables.SubmissionGrades, "1", Graded("7", "0", "-1.00000"))
            .Add(MoodleTables.SubmissionFeedback, "1", ("coursemoduleid", "3"), ("grade", "1"), ("commenttext", "Well done."));

        // Act
        var submission = (await BuildAsync(source, MoodleSubmissionWork.ReadAsync))["1"].Submission;

        // Assert
        Assert.Equal((SubmissionStatus.Graded, null, "Well done."), (submission.Status, submission.Score, submission.Feedback));
    }

    private static StubRecordSource Assignment(params (string Column, string Value)[] values)
    {
        var all = new Dictionary<string, string> { ["coursemoduleid"] = "3", ["courseid"] = "2", ["duedate"] = Due, ["grade"] = "100" };

        foreach (var (column, value) in values)
        {
            all[column] = value;
        }

        return new StubRecordSource().Add(MoodleTables.Assignments, "1", [.. all.Select(value => (value.Key, value.Value))]);
    }

    private static (string, string)[] Work(string userId, string attempt, string status, string time = "900000", string group = "0")
        => [("coursemoduleid", "3"), ("courseid", "2"), ("userid", userId), ("attemptnumber", attempt), ("status", status), ("groupid", group), ("timemodified", time)];

    private static (string, string)[] Graded(string userId, string attempt, string grade)
        => [("coursemoduleid", "3"), ("courseid", "2"), ("userid", userId), ("attemptnumber", attempt), ("grade", grade), ("grader", "50"), ("timemodified", "1200000")];

    private static (string, string)[] File(string component, string area, string itemId, string name, string path = "/")
        => [("component", component), ("filearea", area), ("itemid", itemId), ("filename", name), ("filepath", path), ("contenthash", "abc")];

    private static async Task<IReadOnlyDictionary<string, MoodleSubmissionContent>> BuildAsync(StubRecordSource source, Func<IMoodleRecordSource, CancellationToken, IAsyncEnumerable<MoodleRecord>> read)
    {
        var rows = await MoodleAssignmentRows.GetAsync(source);
        var scores = await MoodleAssignmentRows.GetScoresAsync(source);

        return (await ReadAsync(source, read)).ToDictionary(work => work.Id, work => MoodleSubmissions.Build(work, rows, scores, "grader-here"));
    }

    private static async Task<List<MoodleRecord>> ReadAsync(StubRecordSource source, Func<IMoodleRecordSource, CancellationToken, IAsyncEnumerable<MoodleRecord>> read)
    {
        var works = new List<MoodleRecord>();

        await foreach (var work in read(source, TestContext.Current.CancellationToken))
        {
            works.Add(work);
        }

        return works;
    }
}
