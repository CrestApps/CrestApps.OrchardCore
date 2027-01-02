using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Competencies;

/// <summary>
/// Compares the competencies people are proficient in with the skills they hold here.
/// </summary>
internal sealed class MoodleSkillRatingChecker : MoodleRecordChecker
{
    private readonly IEnumerable<ISkillAssignmentService> _assignments;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleSkillRatingChecker"/> class.
    /// </summary>
    /// <param name="assignments">The skills people hold.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="localClock">The clock of the site.</param>
    public MoodleSkillRatingChecker(
        IEnumerable<ISkillAssignmentService> assignments,
        IClock clock,
        ILocalClock localClock)
        : base(clock, localClock)
    {
        _assignments = assignments;
    }

    /// <inheritdoc />
    public override string Kind => MoodleTables.UserCompetencies;

    /// <inheritdoc />
    public override int Order => MoodleStageOrder.Competencies;

    /// <inheritdoc />
    protected override async Task CompareAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecordCheck> checks, CancellationToken cancellationToken)
    {
        var people = await context.FindTargetsAsync(MoodleTables.Users, checks.Select(check => check.Record.Get("userid")), cancellationToken);
        var skills = await context.FindTargetsAsync(MoodleTables.Competencies, checks.Select(check => check.Record.Get("competencyid")), cancellationToken);

        foreach (var check in checks)
        {
            var userId = people.GetValueOrDefault(check.Record.Get("userid") ?? string.Empty).Id;
            var skillId = skills.GetValueOrDefault(check.Record.Get("competencyid") ?? string.Empty).Id;

            if (_assignments.FirstOrDefault() is not { } assignments || string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(skillId))
            {
                check.Miss();

                continue;
            }

            var held = (await assignments.GetAssignmentsAsync(SkillSubject.User(userId), cancellationToken)).Any(assignment => assignment.SkillId == skillId);

            check.Comparison.Flag(MoodleComparedFields.Proficient, check.Record.GetFlag("proficiency"), held);
            check.Settle();
        }
    }
}
