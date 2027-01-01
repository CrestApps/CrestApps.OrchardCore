using System.Globalization;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Learners;

/// <summary>
/// Carries who is enrolled in what. Several enrolments of one person in one course become one enrollment that each of them
/// gives access to.
/// </summary>
internal sealed class MoodleEnrolmentCarrier : MoodleLearnerCarrier
{
    private MoodleEnrolments _enrolments;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleEnrolmentCarrier"/> class.
    /// </summary>
    /// <param name="learners">Reads and writes enrollments.</param>
    public MoodleEnrolmentCarrier(MoodleLearners learners)
        : base(learners)
    {
    }

    /// <inheritdoc />
    public override string Kind => MoodleTables.Enrolments;

    /// <inheritdoc />
    public override int Order => MoodleStageOrder.Enrolments;

    /// <inheritdoc />
    protected override async Task PrepareAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken)
        => _enrolments = await MoodleEnrolments.GetAsync(context.Source);

    /// <inheritdoc />
    protected override string GetCourseId(MoodleRecord record)
        => _enrolments.GetCourseId(record);

    /// <inheritdoc />
    protected override IEnumerable<string> Describe(MoodleCarryPlan plan, MoodleLearner learner)
    {
        var row = _enrolments.Find(plan.GroupId, plan.Record.Get("userid")).First(row => row.Id == plan.Record.Id);

        if (row.IsOn && row.StartUtc > Learners.UtcNow)
        {
            plan.Reason = new(MoodleReasons.StartsLater, row.StartUtc.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }

        return [row.IsOn.ToString(), row.CohortId, Format(row.StartUtc), Format(row.EndUtc)];
    }

    /// <inheritdoc />
    protected override void Apply(MoodleCarryPlan plan, MoodleLearner learner)
    {
        // The access is made of all enrolments of the person when the learner is saved.
    }

    private static string Format(DateTime? value)
        => value?.Ticks.ToString(CultureInfo.InvariantCulture);
}
