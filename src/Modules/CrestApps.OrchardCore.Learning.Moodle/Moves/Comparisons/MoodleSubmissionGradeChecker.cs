using System.Runtime.CompilerServices;
using CrestApps.OrchardCore.Learning.Coursework.Core.Services;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Coursework;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Comparisons;

/// <summary>
/// Compares the grades nothing was handed in for. The others are compared with the work.
/// </summary>
internal sealed class MoodleSubmissionGradeChecker : MoodleWorkChecker
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleSubmissionGradeChecker"/> class.
    /// </summary>
    /// <param name="submissions">The submissions.</param>
    /// <param name="files">The files of this site.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="localClock">The clock of the site.</param>
    public MoodleSubmissionGradeChecker(
        SubmissionStore submissions,
        MoodleStoredFiles files,
        IClock clock,
        ILocalClock localClock)
        : base(submissions, files, clock, localClock)
    {
    }

    /// <inheritdoc />
    public override string Kind => MoodleTables.SubmissionGrades;

    /// <inheritdoc />
    public override async IAsyncEnumerable<MoodleRecord> ReadAsync(MoodleCarryContext context, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await foreach (var grade in MoodleSubmissionWork.ReadGradesAsync(context.Source, cancellationToken))
        {
            if (grade.Get(MoodleSubmissionWork.WorkId) is null)
            {
                yield return grade;
            }
        }
    }
}
