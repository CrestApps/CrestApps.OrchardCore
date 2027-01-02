using System.Runtime.CompilerServices;
using CrestApps.OrchardCore.Learning.Coursework.Core.Services;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Coursework;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Comparisons;

/// <summary>
/// Compares what learners handed in, without the work of teams.
/// </summary>
internal sealed class MoodleSubmissionChecker : MoodleWorkChecker
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleSubmissionChecker"/> class.
    /// </summary>
    /// <param name="submissions">The submissions.</param>
    /// <param name="files">The files of this site.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="localClock">The clock of the site.</param>
    public MoodleSubmissionChecker(
        SubmissionStore submissions,
        MoodleStoredFiles files,
        IClock clock,
        ILocalClock localClock)
        : base(submissions, files, clock, localClock)
    {
    }

    /// <inheritdoc />
    public override string Kind => MoodleTables.Submissions;

    /// <inheritdoc />
    public override async IAsyncEnumerable<MoodleRecord> ReadAsync(MoodleCarryContext context, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var rows = await MoodleAssignmentRows.GetAsync(context.Source);

        await foreach (var work in MoodleSubmissionWork.ReadAsync(context.Source, cancellationToken))
        {
            if (!rows.IsOfTeams(work.Get("coursemoduleid")))
            {
                yield return work;
            }
        }
    }
}
