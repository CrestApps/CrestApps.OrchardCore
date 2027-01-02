using System.Globalization;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Coursework.Core.Services;
using CrestApps.OrchardCore.Learning.Coursework.Models;
using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Coursework;

/// <summary>
/// Makes a submission from an attempt of Moodle.
/// </summary>
internal static class MoodleSubmissions
{
    private const string Released = "released";

    /// <summary>
    /// Makes a submission.
    /// </summary>
    /// <param name="work">The attempt with its rows, or a grade nothing was handed in for.</param>
    /// <param name="rows">The assignments.</param>
    /// <param name="scores">The scores of the gradebook, as <see cref="MoodleAssignmentRows.GetScoresAsync"/> gives them.</param>
    /// <param name="graderId">The grader here, or <see langword="null"/>.</param>
    /// <returns>The submission and its files.</returns>
    public static MoodleSubmissionContent Build(MoodleRecord work, MoodleAssignmentRows rows, IReadOnlyDictionary<(string ModuleId, string UserId), decimal> scores, string graderId)
    {
        var moduleId = work.Get("coursemoduleid");
        var assignment = rows.Find(moduleId);
        var flags = work.ChildrenOf(MoodleTables.SubmissionFlags).FirstOrDefault();
        var due = flags?.GetTimeUtc("extensionduedate") ?? assignment?.GetTimeUtc("duedate");
        var submitted = work.GetTimeUtc("timemodified") ?? work.GetTimeUtc("timecreated") ?? default;
        var hasContent = MoodleSubmissionWork.HasContent(work);
        var isLast = work.GetFlag(MoodleSubmissionWork.IsLast);
        var submission = new Submission
        {
            Attempt = (int)work.GetNumber("attemptnumber") + 1,
            Current = isLast,
            Text = hasContent ? NullIfEmpty(string.Join('\n', work.ChildrenOf(MoodleTables.SubmissionTexts).Select(text => MoodleQuestionMapper.Lines(text.Get("onlinetext"))))) : null,
            SignOff = !hasContent,
            SubmittedUtc = submitted,
            DueUtc = hasContent ? due : null,
            DaysLate = hasContent ? CourseworkLatePolicy.GetDaysLate(due, submitted) : 0,
            Status = SubmissionStatus.Submitted,
        };

        submission.Late = submission.DaysLate > 0;

        var reason = Grade(submission, work, rows, scores, graderId, isHeld: assignment?.GetFlag("markingworkflow") == true && flags?.Get("workflowstate") != Released);

        if (submission.Status == SubmissionStatus.Graded && (!isLast || work.GetFlag(MoodleSubmissionWork.IsReopened)))
        {
            GiveBack(submission);
        }

        var files = work.ChildrenOf(MoodleTables.Files).ToLookup(MoodleSubmissionWork.IsWork);

        return new MoodleSubmissionContent(
            submission,
            [.. files[true]],
            reason?.Code == MoodleReasons.GradeNotReleased ? [] : [.. files[false]],
            reason ?? (assignment?.GetFlag("blindmarking") == true && !assignment.GetFlag("revealidentities") ? new ImportReason(MoodleReasons.GradedBlind) : null));
    }

    /// <summary>
    /// Gets the score of an attempt, also when it was given back.
    /// </summary>
    /// <param name="submission">The submission.</param>
    /// <returns>The percentage, or <see langword="null"/>.</returns>
    public static decimal? GetScore(Submission submission)
        => submission.Status == SubmissionStatus.Returned ? submission.History.LastOrDefault()?.Score : submission.Score;

    /// <summary>
    /// Gets the name of a file, with the folders it was in.
    /// </summary>
    /// <param name="file">The row of the file.</param>
    /// <returns>The name.</returns>
    public static string GetFileName(MoodleRecord file)
        => string.Join(" - ", [.. (file.Get("filepath") ?? string.Empty).Split('/', StringSplitOptions.RemoveEmptyEntries), file.Get("filename")]);

    private static ImportReason Grade(Submission submission, MoodleRecord work, MoodleAssignmentRows rows, IReadOnlyDictionary<(string ModuleId, string UserId), decimal> scores, string graderId, bool isHeld)
    {
        var points = MoodleSubmissionWork.GetPoints(work);
        var hasFeedback = MoodleSubmissionWork.HasFeedback(work);

        if (isHeld && (points is not null || hasFeedback))
        {
            return new ImportReason(MoodleReasons.GradeNotReleased, points?.ToString("0.##", CultureInfo.InvariantCulture) ?? "-");
        }

        var range = rows.GetRange(work.Get("coursemoduleid"));
        var grade = MoodleSubmissionWork.GetGrade(work);

        submission.Feedback = NullIfEmpty(string.Join('\n', work.ChildrenOf(MoodleTables.SubmissionFeedback).Select(comment => MoodleQuestionMapper.Lines(comment.Get("commenttext")))));

        if (range is { } limits && points is { } given)
        {
            var raw = Round((given - limits.Minimum) / (limits.Maximum - limits.Minimum) * 100m);

            submission.RawScore = raw;
            submission.Score = raw;
            submission.LatePenaltyPercent = 0;
            submission.Points = limits.IsPoints ? given : null;
            submission.MaxPoints = limits.IsPoints ? limits.Maximum : null;

            if (grade.GetDecimal("penalty") is > 0 and var penalty)
            {
                // The gradebook has what was really taken off. It knows only the last attempt.
                submission.Score = submission.Current && scores.TryGetValue((work.Get("coursemoduleid"), work.Get("userid")), out var left) && left >= 0 && left <= raw
                    ? Round(left)
                    : CourseworkLatePolicy.Apply(raw, penalty);
                submission.LatePenaltyPercent = raw > 0 ? Round((raw - submission.Score.Value) / raw * 100m) : Math.Clamp(penalty, 0, 100);
            }
        }
        else if (range is not null || !hasFeedback)
        {
            // The grader hasn't given it a grade yet.
            return null;
        }

        submission.Status = SubmissionStatus.Graded;
        submission.GraderId = graderId;
        submission.GradedUtc = grade?.GetTimeUtc("timemodified");

        return null;
    }

    // A grade of work the learner was to hand in once more counts no longer, and stays in the history, as when it happens here.
    private static void GiveBack(Submission submission)
    {
        submission.History.Add(new SubmissionGrade
        {
            Score = submission.Score,
            RawScore = submission.RawScore,
            LatePenaltyPercent = submission.LatePenaltyPercent,
            Points = submission.Points,
            MaxPoints = submission.MaxPoints,
            Feedback = submission.Feedback,
            GraderId = submission.GraderId,
            GradedUtc = submission.GradedUtc,
            ReplacedBy = submission.GraderId,
            ReplacedUtc = submission.GradedUtc ?? submission.SubmittedUtc,
            Reason = "Returned for resubmission.",
        });
        submission.Status = SubmissionStatus.Returned;
        submission.ReturnedBy = submission.GraderId;
        submission.ReturnedUtc = submission.GradedUtc;
        submission.Score = null;
        submission.RawScore = null;
        submission.LatePenaltyPercent = null;
        submission.Points = null;
        submission.MaxPoints = null;
    }

    private static decimal Round(decimal value)
        => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    private static string NullIfEmpty(string text)
        => string.IsNullOrWhiteSpace(text) ? null : text;
}
