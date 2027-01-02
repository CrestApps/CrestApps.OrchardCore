using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Comparisons;

/// <summary>
/// Compares who completed which course, and when.
/// </summary>
internal sealed class MoodleCourseCompletionChecker : MoodleLearnerChecker
{
    public MoodleCourseCompletionChecker(
        EnrollmentStore enrollments,
        EnrollmentProgressStore progress,
        IClock clock,
        ILocalClock localClock)
        : base(enrollments, progress, clock, localClock)
    {
    }

    public override string Kind => MoodleTables.CourseCompletions;

    public override int Order => MoodleStageOrder.CourseCompletion;

    protected override string GetSubject(MoodleRecord record)
        => record.Get("course");

    protected override void Compare(MoodleCarryContext context, MoodleRecord record, MoodleComparison comparison, Enrollment enrollment, EnrollmentProgress progress)
        => comparison.Date(MoodleComparedFields.CompletedOn, record.GetTimeUtc("timecompleted"), enrollment.CompletedUtc);
}
