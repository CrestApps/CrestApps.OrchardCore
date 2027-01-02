using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Competencies;

/// <summary>
/// Lists the ratings that count in one course alone. The rating of the person for the whole site becomes their skill.
/// </summary>
internal sealed class MoodleCourseRatingNotes : IMoodleRecordCarrier
{
    /// <inheritdoc />
    public string Kind => MoodleTables.CourseUserCompetencies;

    /// <inheritdoc />
    public int Order => MoodleStageOrder.Competencies;

    /// <inheritdoc />
    public async Task<IReadOnlyList<MoodleCarryPlan>> PlanAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken = default)
    {
        var competencies = await MoodleCompetencies.GetAsync(context.Source);

        return
        [
            .. records.Select(record => new MoodleCarryPlan(record)
            {
                GroupId = record.Get("courseid"),
                Label = competencies.GetValueOrDefault(record.Get("competencyid") ?? string.Empty)?.Name,
            }.Skip(MoodleReasons.RatedInCourse)),
        ];
    }

    /// <inheritdoc />
    public Task CarryAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
