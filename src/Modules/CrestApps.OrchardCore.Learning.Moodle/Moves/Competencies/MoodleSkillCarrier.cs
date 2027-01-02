using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Skills;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Competencies;

/// <summary>
/// Makes a skill of each competency. Its framework is the category of the skill.
/// </summary>
internal sealed class MoodleSkillCarrier : IMoodleRecordCarrier
{
    private readonly IEnumerable<ISkillManager> _skills;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleSkillCarrier"/> class.
    /// </summary>
    /// <param name="skills">The skills of the site. There are none while their feature is off.</param>
    public MoodleSkillCarrier(IEnumerable<ISkillManager> skills)
    {
        _skills = skills;
    }

    /// <inheritdoc />
    public string Kind => MoodleTables.Competencies;

    /// <inheritdoc />
    public int Order => MoodleStageOrder.Competencies;

    /// <inheritdoc />
    public async Task<IReadOnlyList<MoodleCarryPlan>> PlanAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken = default)
    {
        var competencies = await MoodleCompetencies.GetAsync(context.Source);
        var entries = await context.FindAsync(Kind, records.Select(record => record.Id), cancellationToken);
        var plans = new List<MoodleCarryPlan>();

        foreach (var record in records)
        {
            var competency = competencies[record.Id];
            var plan = new MoodleCarryPlan(record)
            {
                Label = competency.Name,
                SourceHash = MoodleHash.Of(competency.Name, competency.Framework, record.Get("description")),
                State = competency,
            };

            plans.Add(plan);

            if (_skills.FirstOrDefault() is not { } skills)
            {
                plan.Skip(MoodleReasons.FeatureOff, SkillsConstants.Features.Skills);
            }
            else if (!context.Answers.Is(MoodleCompetencyAnswers.Competencies, MoodleCompetencyAnswers.Bring))
            {
                plan.Skip(MoodleReasons.ChosenNot);
            }
            else
            {
                await PlanAsync(skills, plan, entries.GetValueOrDefault(record.Id), competency, cancellationToken);
            }

            if (plan.IsWrite && competency.Parent is not null)
            {
                plan.Reason = new ImportReason(MoodleReasons.CompetencyNested, [competency.Parent]);
            }
        }

        return plans;
    }

    /// <inheritdoc />
    public async Task CarryAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, CancellationToken cancellationToken = default)
    {
        foreach (var plan in plans.Where(plan => plan.IsWrite))
        {
            var skills = _skills.First();
            var competency = (MoodleCompetencyInfo)plan.State;
            var isNew = plan.Outcome == ImportOutcome.Created;
            var skill = isNew ? await skills.NewAsync(cancellationToken: cancellationToken) : await skills.FindByIdAsync(plan.Target.Id, cancellationToken);

            skill.Name = await FindFreeNameAsync(skills, skill, competency, cancellationToken);
            skill.Category = competency.Framework;
            skill.Description = string.IsNullOrWhiteSpace(plan.Record.Get("description")) ? null : MoodleQuestionMapper.Plain(plan.Record.Get("description"));

            var validation = await skills.ValidateAsync(skill, cancellationToken);

            if (!validation.Succeeded)
            {
                plan.Fail(MoodleReasons.Refused, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));

                continue;
            }

            if (isNew)
            {
                await skills.CreateAsync(skill, cancellationToken);
            }
            else
            {
                await skills.UpdateAsync(skill, cancellationToken: cancellationToken);
            }

            plan.Target = new RecordRef(MoodleTargetKinds.Skill, skill.ItemId);
            plan.TargetVersion = GetVersion(skill);
        }
    }

    private static string GetVersion(Skill skill)
        => MoodleHash.Of(skill.Name, skill.Category, skill.Description);

    private static async Task PlanAsync(ISkillManager skills, MoodleCarryPlan plan, ImportLedgerEntry entry, MoodleCompetencyInfo competency, CancellationToken cancellationToken)
    {
        if (entry is { Target.IsEmpty: false })
        {
            var skill = await skills.FindByIdAsync(entry.Target.Id, cancellationToken);

            if (skill is not null && entry.TargetVersion is null)
            {
                // It was here before the move, so it stays as it is.
                plan.Target = entry.Target;
                plan.Settle(ImportOutcome.Unchanged);

                return;
            }

            plan.TargetVersion = skill is null ? null : GetVersion(skill);
            plan.Compare(entry, plan.TargetVersion);

            return;
        }

        if (await skills.FindByNameAsync(competency.Name, cancellationToken) is { } same && IsSameCategory(same.Category, competency.Framework))
        {
            plan.Target = new RecordRef(MoodleTargetKinds.Skill, same.ItemId);
            plan.Settle(ImportOutcome.Matched);

            return;
        }

        plan.Settle(ImportOutcome.Created);
    }

    private static bool IsSameCategory(string here, string framework)
        => string.IsNullOrEmpty(here) || string.IsNullOrEmpty(framework) || string.Equals(here, framework, StringComparison.OrdinalIgnoreCase);

    // Two frameworks may have a competency of the same name, and the name of a skill is unique here.
    private static async Task<string> FindFreeNameAsync(ISkillManager skills, Skill skill, MoodleCompetencyInfo competency, CancellationToken cancellationToken)
    {
        var name = competency.Name;

        for (var number = 1; await skills.FindByNameAsync(name, cancellationToken) is { } other && other.ItemId != skill.ItemId; number++)
        {
            name = number == 1 && !string.IsNullOrEmpty(competency.Framework)
                ? $"{competency.Name} ({competency.Framework})"
                : $"{competency.Name} ({number + 1})";
        }

        return name;
    }
}
