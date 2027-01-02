using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Coursework.Core.Services;
using CrestApps.OrchardCore.Learning.Coursework.Services;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Courses;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Learners;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Coursework;

/// <summary>
/// Moves what learners handed in. The work of a team is only told apart here: <see cref="MoodleTeamWorkCarrier"/> gives it
/// to each member.
/// </summary>
internal sealed class MoodleSubmissionCarrier : MoodleWorkCarrier
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleSubmissionCarrier"/> class.
    /// </summary>
    /// <param name="learners">The learners.</param>
    /// <param name="submissions">The submissions.</param>
    /// <param name="importer">Writes past submissions.</param>
    /// <param name="contentManager">The content manager.</param>
    public MoodleSubmissionCarrier(
        MoodleLearners learners,
        SubmissionStore submissions,
        ISubmissionImporter importer,
        IContentManager contentManager)
        : base(learners, submissions, importer, contentManager)
    {
    }

    /// <inheritdoc />
    public override string Kind => MoodleTables.Submissions;

    /// <inheritdoc />
    public override IAsyncEnumerable<MoodleRecord> ReadAsync(MoodleCarryContext context, CancellationToken cancellationToken = default)
        => MoodleSubmissionWork.ReadAsync(context.Source, cancellationToken);

    /// <inheritdoc />
    public override async Task<IReadOnlyList<MoodleCarryPlan>> PlanAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken = default)
    {
        var rows = await MoodleAssignmentRows.GetAsync(context.Source);
        var activities = await MoodleActivities.GetAsync(context.Source);
        var own = (await base.PlanAsync(context, [.. records.Where(record => !IsOfTeam(record))], cancellationToken)).ToDictionary(plan => plan.Record);

        return [.. records.Select(record => own.GetValueOrDefault(record) ?? SettleTeam(record))];

        bool IsOfTeam(MoodleRecord record)
            => rows.IsOfTeams(record.Get("coursemoduleid"));

        MoodleCarryPlan SettleTeam(MoodleRecord record)
        {
            var activity = activities.GetValueOrDefault(record.Get("coursemoduleid") ?? string.Empty);
            var plan = new MoodleCarryPlan(record) { GroupId = activity?.CourseId, Label = activity?.Name };

            // The row of a member says only that they agreed.
            return record.GetNumber("userid") == 0 && record.GetNumber("groupid") != 0 && !rows.Groups[record.Get("groupid")].Any()
                ? plan.Skip(MoodleReasons.NoTeamMembers)
                : plan.Settle(ImportOutcome.Matched, MoodleReasons.PartOfTeamWork);
        }
    }
}
