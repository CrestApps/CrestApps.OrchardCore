using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Learners;

/// <summary>
/// Carries who completed which course, and when. Moodle also has a row for those who only began, which tells when.
/// </summary>
internal sealed class MoodleCourseCompletionCarrier : MoodleLearnerCarrier
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleCourseCompletionCarrier"/> class.
    /// </summary>
    /// <param name="learners">Reads and writes enrollments.</param>
    public MoodleCourseCompletionCarrier(MoodleLearners learners)
        : base(learners)
    {
    }

    /// <inheritdoc />
    public override string Kind => MoodleTables.CourseCompletions;

    /// <inheritdoc />
    public override int Order => MoodleStageOrder.CourseCompletion;

    /// <inheritdoc />
    protected override string GetCourseId(MoodleRecord record)
        => record.Get("course");

    /// <inheritdoc />
    protected override IEnumerable<string> Describe(MoodleCarryPlan plan, MoodleLearner learner)
        => [plan.Record.Get("timestarted"), plan.Record.Get("timecompleted")];

    /// <inheritdoc />
    protected override void Apply(MoodleCarryPlan plan, MoodleLearner learner)
    {
        var enrollment = learner.Enrollment;
        var completedUtc = plan.Record.GetTimeUtc("timecompleted");
        var startedUtc = plan.Record.GetTimeUtc("timestarted");

        // Moodle writes when its own task saw the learner first, which may be after they were done.
        if (startedUtc is not null && !(startedUtc > completedUtc) && (enrollment.StartedUtc is null || startedUtc < enrollment.StartedUtc))
        {
            enrollment.StartedUtc = startedUtc;
        }

        enrollment.CompletedUtc = completedUtc;
    }
}
