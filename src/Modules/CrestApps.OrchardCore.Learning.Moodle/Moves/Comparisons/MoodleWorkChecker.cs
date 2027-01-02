using CrestApps.OrchardCore.Learning.Coursework.Core.Services;
using CrestApps.OrchardCore.Learning.Coursework.Models;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Coursework;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Comparisons;

/// <summary>
/// Compares submitted work: when it was handed in, its text, the content of its files, the score and the feedback.
/// </summary>
internal abstract class MoodleWorkChecker : MoodleRecordChecker
{
    private const int LongestText = 80;

    private readonly SubmissionStore _submissions;
    private readonly MoodleStoredFiles _files;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleWorkChecker"/> class.
    /// </summary>
    /// <param name="submissions">The submissions.</param>
    /// <param name="files">The files of this site.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="localClock">The clock of the site.</param>
    protected MoodleWorkChecker(
        SubmissionStore submissions,
        MoodleStoredFiles files,
        IClock clock,
        ILocalClock localClock)
        : base(clock, localClock)
    {
        _submissions = submissions;
        _files = files;
    }

    /// <inheritdoc />
    public override int Order => MoodleStageOrder.Attempts;

    /// <inheritdoc />
    public override bool CanRead(IMoodleRecordSource source)
        => source.Tables.Contains(MoodleTables.Submissions);

    /// <inheritdoc />
    protected override async Task CompareAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecordCheck> checks, CancellationToken cancellationToken)
    {
        var contents = await MoodleWorkCarrier.BuildAsync(context, [.. checks.Select(check => check.Record)], cancellationToken);

        foreach (var check in checks)
        {
            if (await _submissions.FindByIdAsync(check.Target.Id, cancellationToken) is not { } submission)
            {
                check.Miss();

                continue;
            }

            await CompareAsync(check, contents[check.Record.Id], submission, cancellationToken);
            check.Settle();
        }
    }

    /// <summary>
    /// Compares one submission.
    /// </summary>
    /// <param name="check">The comparison.</param>
    /// <param name="content">What Moodle has.</param>
    /// <param name="submission">The submission here.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    protected virtual async Task CompareAsync(MoodleRecordCheck check, MoodleSubmissionContent content, Submission submission, CancellationToken cancellationToken)
    {
        check.Comparison.Date(MoodleComparedFields.HandedInOn, content.Submission.SubmittedUtc, submission.SubmittedUtc);
        check.Comparison.Percent(MoodleComparedFields.Score, MoodleSubmissions.GetScore(content.Submission), MoodleSubmissions.GetScore(submission));
        check.Comparison.Text(MoodleComparedFields.Text, Shorten(content.Submission.Text), Shorten(submission.Text));
        check.Comparison.Text(MoodleComparedFields.Feedback, Shorten(content.Submission.Feedback), Shorten(submission.Feedback));
        check.Comparison.Text(
            MoodleComparedFields.File,
            Join(content.Work.Concat(content.Feedback).Select(file => file.Get("contenthash"))),
            Join(await _files.HashSubmissionAsync(submission, cancellationToken)));
    }

    private static string Join(IEnumerable<string> hashes)
        => string.Join(", ", hashes.Order(StringComparer.OrdinalIgnoreCase));

    // A long text shows its beginning, and a mark that differs when the rest does.
    private static string Shorten(string text)
        => text is null || text.Length <= LongestText ? text : $"{text[..LongestText]}… ({MoodleHash.Of(text)[..8]})";
}
