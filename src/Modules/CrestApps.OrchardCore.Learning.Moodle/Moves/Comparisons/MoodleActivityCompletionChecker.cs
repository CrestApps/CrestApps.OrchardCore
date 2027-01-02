using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Records;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Comparisons;

/// <summary>
/// Compares what people did in Moodle, activity by activity, with their progress here.
/// </summary>
internal sealed class MoodleActivityCompletionChecker : MoodleLearnerChecker
{
    private IReadOnlyDictionary<string, RecordRef> _items;

    public MoodleActivityCompletionChecker(
        EnrollmentStore enrollments,
        EnrollmentProgressStore progress,
        IClock clock,
        ILocalClock localClock)
        : base(enrollments, progress, clock, localClock)
    {
    }

    public override string Kind => MoodleTables.CourseModuleCompletions;

    public override int Order => MoodleStageOrder.ActivityCompletion;

    protected override async Task PrepareAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken)
        => _items = await context.FindTargetsAsync(MoodleTables.CourseModules, records.Select(GetSubject), cancellationToken);

    protected override string GetSubject(MoodleRecord record)
        => record.Get("coursemoduleid");

    protected override void Compare(MoodleCarryContext context, MoodleRecord record, MoodleComparison comparison, Enrollment enrollment, EnrollmentProgress progress)
    {
        var item = progress.Find(_items.GetValueOrDefault(GetSubject(record) ?? string.Empty).Id);
        var state = record.Get("completionstate") switch
        {
            "1" or "2" => MoodleComparedValues.Completed,
            "3" => MoodleComparedValues.Failed,
            _ => MoodleComparedValues.InProgress,
        };

        comparison.Text(MoodleComparedFields.State, state, Describe(item?.State));

        if (state == MoodleComparedValues.Completed)
        {
            comparison.Date(MoodleComparedFields.CompletedOn, record.GetTimeUtc("timemodified"), item?.CompletedUtc);
        }
    }

    private static string Describe(CourseItemState? state)
        => state switch
        {
            CourseItemState.Completed => MoodleComparedValues.Completed,
            CourseItemState.Failed => MoodleComparedValues.Failed,
            CourseItemState.InProgress => MoodleComparedValues.InProgress,
            null or CourseItemState.NotStarted => null,
            _ => state.ToString(),
        };
}
