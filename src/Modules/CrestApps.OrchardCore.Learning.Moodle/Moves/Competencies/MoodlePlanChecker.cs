using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Programs.Models;
using CrestApps.OrchardCore.Learning.Programs.Services;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Competencies;

/// <summary>
/// Compares the learning plans of people with their progress on the path here.
/// </summary>
internal sealed class MoodlePlanChecker : MoodleRecordChecker
{
    private readonly IEnumerable<ILearningPathService> _paths;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodlePlanChecker"/> class.
    /// </summary>
    /// <param name="paths">The learning paths.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="localClock">The clock of the site.</param>
    public MoodlePlanChecker(
        IEnumerable<ILearningPathService> paths,
        IClock clock,
        ILocalClock localClock)
        : base(clock, localClock)
    {
        _paths = paths;
    }

    /// <inheritdoc />
    public override string Kind => MoodleTables.Plans;

    /// <inheritdoc />
    public override int Order => MoodleStageOrder.LearningPlans;

    /// <inheritdoc />
    protected override async Task CompareAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecordCheck> checks, CancellationToken cancellationToken)
    {
        var people = await context.FindTargetsAsync(MoodleTables.Users, checks.Select(check => check.Record.Get("userid")), cancellationToken);
        var templates = await context.FindTargetsAsync(MoodleTables.PlanTemplates, checks.Select(check => MoodlePlanState.GetTemplateId(check.Record)), cancellationToken);

        foreach (var check in checks)
        {
            var userId = people.GetValueOrDefault(check.Record.Get("userid") ?? string.Empty).Id;
            var pathId = templates.GetValueOrDefault(MoodlePlanState.GetTemplateId(check.Record) ?? string.Empty).Id;

            if (_paths.FirstOrDefault() is not { } paths || await paths.FindProgressAsync(pathId, userId, cancellationToken) is not { } progress)
            {
                check.Miss();

                continue;
            }

            var isComplete = MoodlePlanState.Get(check.Record) == LearningPathState.Completed;

            check.Comparison
                .Flag(MoodleComparedFields.State, isComplete, progress.State == LearningPathState.Completed)
                .Date(MoodleComparedFields.CompletedOn, isComplete ? check.Record.GetTimeUtc("timemodified") : null, progress.CompletedUtc);
            check.Settle();
        }
    }
}
