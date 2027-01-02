using System.Globalization;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Skills;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Competencies;

/// <summary>
/// Gives people the skills they are proficient in.
/// </summary>
internal sealed class MoodleSkillRatingCarrier : IMoodleRecordCarrier
{
    private readonly IEnumerable<ISkillAssignmentService> _assignments;
    private readonly ILocalClock _localClock;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleSkillRatingCarrier"/> class.
    /// </summary>
    /// <param name="assignments">The skills people hold. There are none while their feature is off.</param>
    /// <param name="localClock">The clock of the site.</param>
    public MoodleSkillRatingCarrier(
        IEnumerable<ISkillAssignmentService> assignments,
        ILocalClock localClock)
    {
        _assignments = assignments;
        _localClock = localClock;
    }

    /// <inheritdoc />
    public string Kind => MoodleTables.UserCompetencies;

    /// <inheritdoc />
    public int Order => MoodleStageOrder.Competencies;

    /// <inheritdoc />
    public int BatchSize => 50;

    /// <inheritdoc />
    public async Task<IReadOnlyList<MoodleCarryPlan>> PlanAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken = default)
    {
        var competencies = await MoodleCompetencies.GetAsync(context.Source);
        var entries = await context.FindAsync(Kind, records.Select(record => record.Id), cancellationToken);
        var skills = await context.FindTargetsAsync(MoodleTables.Competencies, records.Select(record => record.Get("competencyid")), cancellationToken);
        var people = await context.FindTargetsAsync(MoodleTables.Users, records.Select(record => record.Get("userid")), cancellationToken);
        var plans = new List<MoodleCarryPlan>();

        foreach (var record in records)
        {
            var plan = new MoodleCarryPlan(record) { Label = competencies.GetValueOrDefault(record.Get("competencyid") ?? string.Empty)?.Name };

            plans.Add(plan);

            if (!_assignments.Any())
            {
                plan.Skip(MoodleReasons.FeatureOff, SkillsConstants.Features.Skills);
            }
            else if (!context.Answers.Is(MoodleCompetencyAnswers.Competencies, MoodleCompetencyAnswers.Bring))
            {
                plan.Skip(MoodleReasons.ChosenNot);
            }
            else if (!record.GetFlag("proficiency"))
            {
                plan.Skip(MoodleReasons.NotProficient);
            }
            else if (MoodleCarryContext.HasParent(plan, skills, record.Get("competencyid"), MoodleReasons.ParentNotBrought, out var skill) &&
                MoodleCarryContext.HasParent(plan, people, record.Get("userid"), MoodleReasons.PersonNotBrought, out var person))
            {
                var input = new SkillAssignmentInput
                {
                    SkillId = skill.Id,
                    Proficiency = Math.Clamp(ParseLevel(context.Answers), SkillProficiency.Minimum, SkillProficiency.Maximum),
                    EffectiveFrom = record.GetTimeUtc("timemodified") is { } rated ? DateOnly.FromDateTime((await _localClock.ConvertToLocalAsync(rated)).DateTime) : null,
                };

                plan.State = (person.Id, input);
                plan.SourceHash = MoodleHash.Of(person.Id, skill.Id, input.Proficiency.ToString(CultureInfo.InvariantCulture), Format(input.EffectiveFrom));
                await PlanAsync(plan, entries.GetValueOrDefault(record.Id), person.Id, input, cancellationToken);
            }
        }

        return plans;
    }

    /// <inheritdoc />
    public async Task CarryAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, CancellationToken cancellationToken = default)
    {
        foreach (var plan in plans.Where(plan => plan.IsWrite))
        {
            var (userId, input) = ((string, SkillAssignmentInput))plan.State;
            var result = await _assignments.First().AssignAsync(SkillSubject.User(userId), input, "Moodle", cancellationToken);

            if (!result.Succeeded)
            {
                plan.Fail(MoodleReasons.Refused, string.Join(" ", result.Errors));

                continue;
            }

            var assignment = await FindAsync(userId, input.SkillId, cancellationToken);

            plan.Target = new RecordRef(MoodleTargetKinds.SkillAssignment, assignment.ItemId);
            plan.TargetVersion = GetVersion(assignment);
        }
    }

    private static int ParseLevel(MoodleAnswers answers)
        => int.TryParse(answers.Get(MoodleCompetencyAnswers.Level), NumberStyles.None, CultureInfo.InvariantCulture, out var level) ? level : SkillProficiency.Default;

    private static string Format(DateOnly? day)
        => day?.ToString("O", CultureInfo.InvariantCulture);

    private static string GetVersion(SkillAssignment assignment)
        => MoodleHash.Of(assignment.Proficiency.ToString(CultureInfo.InvariantCulture), Format(assignment.EffectiveFrom), Format(assignment.EffectiveTo));

    private async Task<SkillAssignment> FindAsync(string userId, string skillId, CancellationToken cancellationToken)
        => (await _assignments.First().GetAssignmentsAsync(SkillSubject.User(userId), cancellationToken)).FirstOrDefault(assignment => assignment.SkillId == skillId);

    private async Task PlanAsync(MoodleCarryPlan plan, ImportLedgerEntry entry, string userId, SkillAssignmentInput input, CancellationToken cancellationToken)
    {
        var assignment = string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(input.SkillId) ? null : await FindAsync(userId, input.SkillId, cancellationToken);

        if (entry is { Target.IsEmpty: false, TargetVersion: not null })
        {
            plan.TargetVersion = assignment is null ? null : GetVersion(assignment);
            plan.Compare(entry, plan.TargetVersion);
        }
        else if (assignment is not null)
        {
            // What somebody gave them here is newer than what Moodle says.
            plan.Target = new RecordRef(MoodleTargetKinds.SkillAssignment, assignment.ItemId);
            plan.Settle(entry is { Target.IsEmpty: false } ? ImportOutcome.Unchanged : ImportOutcome.Matched);
        }
        else
        {
            plan.Settle(ImportOutcome.Created);
        }
    }
}
