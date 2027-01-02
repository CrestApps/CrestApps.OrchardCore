using CrestApps.OrchardCore.Learning.Coursework.Core.Services;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Coursework;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Comparisons;

/// <summary>
/// Compares the work of a team, as each member has it.
/// </summary>
internal sealed class MoodleTeamWorkChecker : MoodleWorkChecker
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleTeamWorkChecker"/> class.
    /// </summary>
    /// <param name="submissions">The submissions.</param>
    /// <param name="files">The files of this site.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="localClock">The clock of the site.</param>
    public MoodleTeamWorkChecker(
        SubmissionStore submissions,
        MoodleStoredFiles files,
        IClock clock,
        ILocalClock localClock)
        : base(submissions, files, clock, localClock)
    {
    }

    /// <inheritdoc />
    public override string Kind => MoodleLedgerKinds.TeamWork;

    /// <inheritdoc />
    public override IAsyncEnumerable<MoodleRecord> ReadAsync(MoodleCarryContext context, CancellationToken cancellationToken = default)
        => MoodleSubmissionWork.ReadTeamsAsync(context.Source, cancellationToken);
}
