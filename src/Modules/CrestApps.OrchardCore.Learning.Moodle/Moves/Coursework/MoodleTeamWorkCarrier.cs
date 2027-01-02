using CrestApps.OrchardCore.Learning.Coursework.Core.Services;
using CrestApps.OrchardCore.Learning.Coursework.Services;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Learners;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Coursework;

/// <summary>
/// Gives the work of a team to each of its members. Everybody here hands in their own.
/// </summary>
internal sealed class MoodleTeamWorkCarrier : MoodleWorkCarrier
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleTeamWorkCarrier"/> class.
    /// </summary>
    /// <param name="learners">The learners.</param>
    /// <param name="submissions">The submissions.</param>
    /// <param name="importer">Writes past submissions.</param>
    /// <param name="contentManager">The content manager.</param>
    public MoodleTeamWorkCarrier(
        MoodleLearners learners,
        SubmissionStore submissions,
        ISubmissionImporter importer,
        IContentManager contentManager)
        : base(learners, submissions, importer, contentManager)
    {
    }

    /// <inheritdoc />
    public override string Kind => MoodleLedgerKinds.TeamWork;

    /// <inheritdoc />
    public override bool CanRead(IMoodleRecordSource source)
        => source.Tables.Contains(MoodleTables.Submissions);

    /// <inheritdoc />
    public override IAsyncEnumerable<MoodleRecord> ReadAsync(MoodleCarryContext context, CancellationToken cancellationToken = default)
        => MoodleSubmissionWork.ReadTeamsAsync(context.Source, cancellationToken);
}
