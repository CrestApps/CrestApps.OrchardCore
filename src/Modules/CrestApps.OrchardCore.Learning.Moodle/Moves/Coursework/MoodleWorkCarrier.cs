using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Coursework.Core.Services;
using CrestApps.OrchardCore.Learning.Coursework.Models;
using CrestApps.OrchardCore.Learning.Coursework.Services;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Attempts;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Courses;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Learners;
using CrestApps.OrchardCore.Records;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Coursework;

/// <summary>
/// Moves submitted work with its text, files, grade and feedback. Each attempt is a submission here.
/// </summary>
internal abstract class MoodleWorkCarrier : MoodleActivityRecordCarrier
{
    private readonly SubmissionStore _submissions;
    private readonly ISubmissionImporter _importer;
    private readonly IContentManager _contentManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleWorkCarrier"/> class.
    /// </summary>
    /// <param name="learners">The learners.</param>
    /// <param name="submissions">The submissions.</param>
    /// <param name="importer">Writes past submissions.</param>
    /// <param name="contentManager">The content manager.</param>
    protected MoodleWorkCarrier(
        MoodleLearners learners,
        SubmissionStore submissions,
        ISubmissionImporter importer,
        IContentManager contentManager)
        : base(learners)
    {
        _submissions = submissions;
        _importer = importer;
        _contentManager = contentManager;
    }

    /// <inheritdoc />
    public override int BatchSize => 20;

    /// <summary>
    /// Gets the version of a submission, which changes when somebody grades it, gives it back or erases it here. Whether it is
    /// the current one is left out, as a newer one makes it an earlier one.
    /// </summary>
    /// <param name="submission">The submission.</param>
    /// <returns>The version.</returns>
    public static string GetVersion(Submission submission)
        => MoodleHash.Of(
            submission.Status.ToString(),
            $"{submission.Score}",
            submission.Feedback,
            submission.UserId,
            submission.Text,
            $"{submission.Files.Count}",
            $"{submission.History.Count}",
            $"{submission.GradedUtc?.Ticks}",
            $"{submission.ReturnedUtc?.Ticks}");

    /// <summary>
    /// Makes the submissions of records.
    /// </summary>
    /// <param name="context">The run.</param>
    /// <param name="works">The attempts.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What becomes of each, by its id.</returns>
    public static async Task<IReadOnlyDictionary<string, MoodleSubmissionContent>> BuildAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> works, CancellationToken cancellationToken)
    {
        var rows = await MoodleAssignmentRows.GetAsync(context.Source);
        var grades = works.ToDictionary(work => work.Id, MoodleSubmissionWork.GetGrade, StringComparer.Ordinal);
        var graders = await context.FindTargetsAsync(MoodleTables.Users, grades.Values.Select(grade => grade?.Get("grader")), cancellationToken);
        var scores = grades.Values.Any(grade => grade?.GetDecimal("penalty") > 0) ? await MoodleAssignmentRows.GetScoresAsync(context.Source) : [];

        return works.ToDictionary(
            work => work.Id,
            work => MoodleSubmissions.Build(work, rows, scores, graders.GetValueOrDefault(grades[work.Id]?.Get("grader") ?? string.Empty).Id),
            StringComparer.Ordinal);
    }

    /// <inheritdoc />
    protected override string Refuse(MoodleRecord record)
        => MoodleSubmissionWork.IsKept(record) ? null
            : MoodleSubmissionWork.HasContent(record) ? MoodleReasons.DraftNotHandedIn
            : MoodleReasons.NothingHandedIn;

    /// <inheritdoc />
    protected override async Task SettleAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, IReadOnlyDictionary<string, ImportLedgerEntry> entries, CancellationToken cancellationToken)
    {
        var contents = await BuildAsync(context, [.. plans.Select(plan => plan.Record)], cancellationToken);

        foreach (var plan in plans)
        {
            var work = GetWork(plan);
            var content = contents[plan.Record.Id];

            work.Content = content;
            plan.SourceHash = GetHash(plan.Record, content.Submission);

            var entry = entries.GetValueOrDefault(plan.Record.Id);

            // Work that no run brought was handed in here, and is the one that counts.
            if (entry is null && (await _submissions.ListForEnrollmentAsync(work.Learner?.Enrollment?.ItemId, work.ItemId, cancellationToken)).FirstOrDefault(other => other.ImportedFrom != MoodleConstants.Importer) is { } here)
            {
                plan.Target = new RecordRef(MoodleTargetKinds.Submission, here.ItemId);
                plan.Settle(ImportOutcome.Conflict, MoodleReasons.StartedHere);

                continue;
            }

            var existing = string.IsNullOrEmpty(entry?.Target.Id) ? null : await _submissions.FindByIdAsync(entry.Target.Id, cancellationToken);

            plan.Compare(entry, existing is null ? null : GetVersion(existing));

            if (plan.IsWrite)
            {
                plan.Reason = content.Reason;
            }
        }
    }

    /// <inheritdoc />
    protected override async Task<int> CarryAsync(MoodleCarryContext context, MoodleCarryPlan plan, MoodleActivityWork work, CancellationToken cancellationToken)
    {
        var (submission, handedIn, feedback, _) = (MoodleSubmissionContent)work.Content;
        var missing = new List<string>();

        submission.ItemId = plan.Outcome == ImportOutcome.Updated ? plan.Target.Id : null;
        submission.EnrollmentId = work.Learner.Enrollment.ItemId;
        submission.UserId = work.Learner.Enrollment.UserId;
        submission.CourseId = work.Learner.Enrollment.CourseId;
        submission.CourseworkId = work.ItemId;
        submission.CourseworkTitle = (await _contentManager.GetAsync(work.ItemId, VersionOptions.Latest))?.DisplayText;
        submission.ImportedFrom = MoodleConstants.Importer;

        var import = new SubmissionImport
        {
            Submission = submission,
            Files = await OpenAsync(context.Source, handedIn, missing, cancellationToken),
            FeedbackFiles = await OpenAsync(context.Source, feedback, missing, cancellationToken),
        };
        var saved = (await _importer.ImportAsync(import, cancellationToken)).Submission;

        if (saved.Current)
        {
            await ReplaceAsync(saved, cancellationToken);
        }

        if (missing.Count > 0)
        {
            plan.Reason = new ImportReason(MoodleReasons.FilesMissing, $"{missing.Count}");
        }

        plan.Target = new RecordRef(MoodleTargetKinds.Submission, saved.ItemId);
        plan.TargetVersion = GetVersion(saved);

        return saved.Attempt;
    }

    // Only one attempt is the current one. An earlier one somebody graded here isn't written again, so it has to be told.
    private async Task ReplaceAsync(Submission current, CancellationToken cancellationToken)
    {
        foreach (var other in await _submissions.ListForEnrollmentAsync(current.EnrollmentId, current.CourseworkId, cancellationToken))
        {
            if (other.Current && other.ItemId != current.ItemId)
            {
                other.Current = false;
                await _submissions.UpdateAsync(other, cancellationToken);
            }
        }
    }

    private static async Task<IReadOnlyList<SubmissionFileImport>> OpenAsync(IMoodleRecordSource source, IReadOnlyList<MoodleRecord> files, List<string> missing, CancellationToken cancellationToken)
    {
        var found = new List<SubmissionFileImport>();

        foreach (var file in files)
        {
            var hash = file.Get("contenthash");
            var content = await source.OpenFileAsync(hash, cancellationToken);

            if (content is null)
            {
                missing.Add(hash);

                continue;
            }

            await content.DisposeAsync();
            found.Add(new SubmissionFileImport { FileName = MoodleSubmissions.GetFileName(file), OpenAsync = token => source.OpenFileAsync(hash, token) });
        }

        return found;
    }

    private static string GetHash(MoodleRecord record, Submission submission)
        => MoodleHash.Of(
        [
            .. Flatten(record),
            .. record.Children.SelectMany(Flatten),
            $"{submission.Score}",
            $"{submission.Status}",
        ]);

    private static IEnumerable<string> Flatten(MoodleRecord record)
        => record.Values.OrderBy(value => value.Key, StringComparer.Ordinal).SelectMany(value => new[] { value.Key, value.Value });
}
