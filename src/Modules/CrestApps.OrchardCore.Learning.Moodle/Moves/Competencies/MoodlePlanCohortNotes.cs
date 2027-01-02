using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Competencies;

/// <summary>
/// Lists the cohorts that get a learning plan in Moodle. A path is given to a cohort here with required learning, which
/// tells people at once, so it is left to a person.
/// </summary>
internal sealed class MoodlePlanCohortNotes : IMoodleRecordCarrier
{
    /// <inheritdoc />
    public string Kind => MoodleTables.PlanTemplateCohorts;

    /// <inheritdoc />
    public int Order => MoodleStageOrder.LearningPlans;

    /// <inheritdoc />
    public async Task<IReadOnlyList<MoodleCarryPlan>> PlanAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken = default)
    {
        var templates = await MoodlePlanTemplates.GetAsync(context.Source);
        var cohorts = await context.FindAsync(MoodleTables.Cohorts, records.Select(record => record.Get("cohortid")), cancellationToken);

        return
        [
            .. records.Select(record => new MoodleCarryPlan(record) { Label = templates.GetValueOrDefault(record.Get("templateid") ?? string.Empty)?.Name }
                .Skip(MoodleReasons.PlanOfCohort, cohorts.GetValueOrDefault(record.Get("cohortid") ?? string.Empty)?.Label ?? record.Get("cohortid"))),
        ];
    }

    /// <inheritdoc />
    public Task CarryAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
