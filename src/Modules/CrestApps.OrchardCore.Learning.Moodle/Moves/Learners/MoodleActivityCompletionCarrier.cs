using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Courses;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Learners;

/// <summary>
/// Carries which activities a person completed, and when.
/// </summary>
internal sealed class MoodleActivityCompletionCarrier : MoodleLearnerCarrier
{
    private const string Completed = "1";
    private const string Passed = "2";
    private const string Failed = "3";

    private Dictionary<string, MoodleActivityInfo> _activities;
    private IReadOnlyDictionary<string, RecordRef> _items;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleActivityCompletionCarrier"/> class.
    /// </summary>
    /// <param name="learners">Reads and writes enrollments.</param>
    public MoodleActivityCompletionCarrier(MoodleLearners learners)
        : base(learners)
    {
    }

    /// <inheritdoc />
    public override string Kind => MoodleTables.CourseModuleCompletions;

    /// <inheritdoc />
    public override int Order => MoodleStageOrder.ActivityCompletion;

    /// <inheritdoc />
    protected override async Task PrepareAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken)
    {
        _activities = await MoodleActivities.GetAsync(context.Source);
        _items = await context.FindTargetsAsync(MoodleTables.CourseModules, records.Select(record => record.Get("coursemoduleid")), cancellationToken);
    }

    /// <inheritdoc />
    protected override string GetCourseId(MoodleRecord record)
        => _activities.GetValueOrDefault(record.Get("coursemoduleid") ?? string.Empty)?.CourseId;

    /// <inheritdoc />
    protected override IEnumerable<string> Describe(MoodleCarryPlan plan, MoodleLearner learner)
    {
        if (!MoodleCarryContext.HasParent(plan, _items, plan.Record.Get("coursemoduleid"), MoodleReasons.ActivityNotBrought, out var item))
        {
            return null;
        }

        if (learner is not null && item.Id == learner.CourseId)
        {
            plan.Skip(MoodleReasons.PartOfCourse);

            return null;
        }

        return [item.Id, plan.Record.Get("completionstate"), plan.Record.Get("timemodified")];
    }

    /// <inheritdoc />
    protected override void Apply(MoodleCarryPlan plan, MoodleLearner learner)
    {
        var item = learner.GetItem(_items[plan.Record.Get("coursemoduleid")].Id);
        var changedUtc = plan.Record.GetTimeUtc("timemodified");

        item.FirstAccessUtc ??= changedUtc;
        item.LastAccessUtc = changedUtc ?? item.LastAccessUtc;

        switch (plan.Record.Get("completionstate"))
        {
            case Completed or Passed:
                item.State = CourseItemState.Completed;
                item.CompletedUtc = changedUtc;
                item.Passed = plan.Record.Get("completionstate") == Passed ? true : item.Passed;

                break;

            case Failed:
                item.State = CourseItemState.Failed;
                item.CompletedUtc = null;
                item.Passed = false;

                break;

            default:
                item.State = CourseItemState.InProgress;
                item.CompletedUtc = null;

                break;
        }
    }
}
