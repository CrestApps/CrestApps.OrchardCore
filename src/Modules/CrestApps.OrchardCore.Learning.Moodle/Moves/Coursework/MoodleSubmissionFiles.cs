using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Coursework;

/// <summary>
/// The files of submitted work and of the feedback on it.
/// </summary>
internal sealed class MoodleSubmissionFiles
{
    // The files a learner handed in, and the pictures in the text they wrote. Both know the submission.
    private static readonly HashSet<string> _work = new(StringComparer.Ordinal) { "assignsubmission_file/submission_files", "assignsubmission_onlinetext/submissions_onlinetext" };

    // The files of the grader, the pictures in the comment, and the copy they wrote notes on. All know the grade.
    private static readonly HashSet<string> _feedback = new(StringComparer.Ordinal) { "assignfeedback_file/feedback_files", "assignfeedback_comments/feedback", "assignfeedback_editpdf/download" };

    private readonly ILookup<string, MoodleRecord> _bySubmission;
    private readonly ILookup<string, MoodleRecord> _byGrade;

    private MoodleSubmissionFiles(ILookup<string, MoodleRecord> bySubmission, ILookup<string, MoodleRecord> byGrade)
    {
        _bySubmission = bySubmission;
        _byGrade = byGrade;
    }

    /// <summary>
    /// Gets the files of a source. Their rows are read once.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns>The files.</returns>
    public static Task<MoodleSubmissionFiles> GetAsync(IMoodleRecordSource source)
        => source.RememberAsync(nameof(MoodleSubmissionFiles), ReadAsync);

    /// <summary>
    /// Finds the files handed in with a submission.
    /// </summary>
    /// <param name="submissionId">The submission.</param>
    /// <returns>The rows of the files.</returns>
    public IEnumerable<MoodleRecord> FindWork(string submissionId)
        => _bySubmission[submissionId ?? string.Empty];

    /// <summary>
    /// Finds the files that came with the feedback.
    /// </summary>
    /// <param name="gradeId">The grade.</param>
    /// <returns>The rows of the files.</returns>
    public IEnumerable<MoodleRecord> FindFeedback(string gradeId)
        => _byGrade[gradeId ?? string.Empty];

    private static async Task<MoodleSubmissionFiles> ReadAsync(IMoodleRecordSource source)
    {
        var work = new List<MoodleRecord>();
        var feedback = new List<MoodleRecord>();

        await foreach (var file in source.ReadAsync(MoodleTables.Files))
        {
            // Moodle has a row named "." for each folder.
            if (file.Get("filename") is null or "." || file.Get("contenthash") is null)
            {
                continue;
            }

            var area = $"{file.Get("component")}/{file.Get("filearea")}";

            if (_work.Contains(area))
            {
                work.Add(file);
            }
            else if (_feedback.Contains(area))
            {
                feedback.Add(file);
            }
        }

        return new MoodleSubmissionFiles(
            work.ToLookup(file => file.Get("itemid") ?? string.Empty, StringComparer.Ordinal),
            feedback.ToLookup(file => file.Get("itemid") ?? string.Empty, StringComparer.Ordinal));
    }
}
