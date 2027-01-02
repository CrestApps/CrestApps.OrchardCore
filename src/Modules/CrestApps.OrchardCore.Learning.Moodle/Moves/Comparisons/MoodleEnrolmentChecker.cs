using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Learners;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Comparisons;

/// <summary>
/// Compares the enrolments of Moodle with the access a person has here.
/// </summary>
internal sealed class MoodleEnrolmentChecker : MoodleLearnerChecker
{
    private readonly IClock _clock;
    private MoodleEnrolments _enrolments;

    public MoodleEnrolmentChecker(
        EnrollmentStore enrollments,
        EnrollmentProgressStore progress,
        IClock clock,
        ILocalClock localClock)
        : base(enrollments, progress, clock, localClock)
    {
        _clock = clock;
    }

    public override string Kind => MoodleTables.Enrolments;

    public override int Order => MoodleStageOrder.Enrolments;

    protected override async Task PrepareAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken)
        => _enrolments = await MoodleEnrolments.GetAsync(context.Source);

    protected override string GetSubject(MoodleRecord record)
        => _enrolments.GetCourseId(record);

    protected override void Compare(MoodleCarryContext context, MoodleRecord record, MoodleComparison comparison, Enrollment enrollment, EnrollmentProgress progress)
    {
        var rows = _enrolments.Find(_enrolments.GetCourseId(record), record.Get("userid"));
        var row = rows.First(row => row.Id == record.Id);
        var grant = enrollment.Grants.FirstOrDefault(grant => grant.SourceId == $"{context.Run.SourceSystem}:{row.Id}");

        // Who completed a course may look at it here, also when the enrolment in Moodle is off. Access is of the person:
        // one enrolment that is on is enough.
        if (enrollment.Status != EnrollmentStatus.Completed)
        {
            comparison.Flag(MoodleComparedFields.Access, rows.Any(row => row.HasBegun(_clock.UtcNow) && !HasEnded(row.EndUtc)), HasAccess(enrollment));
        }
        else if (rows.Any(row => row.HasBegun(_clock.UtcNow) && !HasEnded(row.EndUtc)))
        {
            comparison.Flag(MoodleComparedFields.Access, inMoodle: true, HasAccess(enrollment));
        }

        if (row.CohortId is null && row.HasBegun(_clock.UtcNow))
        {
            comparison.Date(MoodleComparedFields.AccessEnds, row.EndUtc, grant?.AccessEndsUtc);
        }
    }

    private bool HasAccess(Enrollment enrollment)
        => enrollment.Status is EnrollmentStatus.Active or EnrollmentStatus.Completed && enrollment.Grants.Any(grant => !HasEnded(grant.AccessEndsUtc));

    private bool HasEnded(DateTime? endUtc)
        => endUtc <= _clock.UtcNow;
}
