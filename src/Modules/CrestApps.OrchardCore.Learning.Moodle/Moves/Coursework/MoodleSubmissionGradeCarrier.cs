using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Coursework.Core.Services;
using CrestApps.OrchardCore.Learning.Coursework.Services;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Learners;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Coursework;

/// <summary>
/// Moves the grades of assignments. Most came over with the work they are for. One for something the grader saw a person do
/// becomes a sign-off.
/// </summary>
internal sealed class MoodleSubmissionGradeCarrier : MoodleWorkCarrier
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleSubmissionGradeCarrier"/> class.
    /// </summary>
    /// <param name="learners">The learners.</param>
    /// <param name="submissions">The submissions.</param>
    /// <param name="importer">Writes past submissions.</param>
    /// <param name="contentManager">The content manager.</param>
    public MoodleSubmissionGradeCarrier(
        MoodleLearners learners,
        SubmissionStore submissions,
        ISubmissionImporter importer,
        IContentManager contentManager)
        : base(learners, submissions, importer, contentManager)
    {
    }

    /// <inheritdoc />
    public override string Kind => MoodleTables.SubmissionGrades;

    /// <inheritdoc />
    public override IAsyncEnumerable<MoodleRecord> ReadAsync(MoodleCarryContext context, CancellationToken cancellationToken = default)
        => MoodleSubmissionWork.ReadGradesAsync(context.Source, cancellationToken);

    /// <inheritdoc />
    public override async Task<IReadOnlyList<MoodleCarryPlan>> PlanAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken = default)
    {
        var alone = (await base.PlanAsync(context, [.. records.Where(record => record.Get(MoodleSubmissionWork.WorkId) is null)], cancellationToken)).ToDictionary(plan => plan.Record);
        var works = new Dictionary<(string Kind, string Id), ImportLedgerEntry>();

        foreach (var kind in records.Where(record => !alone.ContainsKey(record)).GroupBy(record => record.Get(MoodleSubmissionWork.WorkKind), record => record.Get(MoodleSubmissionWork.WorkId)))
        {
            foreach (var (id, entry) in await context.FindAsync(kind.Key, kind, cancellationToken))
            {
                works[(kind.Key, id)] = entry;
            }
        }

        return [.. records.Select(record => alone.GetValueOrDefault(record) ?? Follow(record))];

        MoodleCarryPlan Follow(MoodleRecord record)
        {
            var work = works.GetValueOrDefault((record.Get(MoodleSubmissionWork.WorkKind), record.Get(MoodleSubmissionWork.WorkId)));
            var plan = new MoodleCarryPlan(record) { GroupId = work?.GroupId, Label = work?.Label };

            if (work is null)
            {
                return plan.Skip(MoodleReasons.ParentNotBrought);
            }

            plan.Target = work.Target;

            return work.Outcome.IsCarried() && work.Outcome != ImportOutcome.Conflict
                ? plan.Settle(ImportOutcome.Matched, MoodleReasons.PartOfSubmission)
                : plan.Settle(work.Outcome == ImportOutcome.Failed ? ImportOutcome.NotCarried : work.Outcome, work.Outcome == ImportOutcome.Failed ? MoodleReasons.ParentNotBrought : work.Reason?.Code, [.. work.Reason?.Values ?? []]);
        }
    }

    /// <inheritdoc />
    protected override string Refuse(MoodleRecord record)
        => MoodleSubmissionWork.IsKept(record) ? null : MoodleReasons.NotGraded;
}
