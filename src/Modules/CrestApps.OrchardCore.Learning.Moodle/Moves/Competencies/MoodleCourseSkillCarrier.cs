using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Certifications;
using CrestApps.OrchardCore.Learning.Certifications.Models;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Courses;
using CrestApps.OrchardCore.Records;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Competencies;

/// <summary>
/// Gives courses the skills that completing them earns.
/// </summary>
internal sealed class MoodleCourseSkillCarrier : IMoodleRecordCarrier
{
    // In Moodle the other outcomes only add evidence, or recommend the competency for a review.
    private const string OutcomeComplete = "2";

    private readonly IContentDefinitionManager _definitions;
    private readonly IContentManager _contentManager;
    private readonly MoodleCourseWriter _courses;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleCourseSkillCarrier"/> class.
    /// </summary>
    /// <param name="definitions">Says whether courses can earn skills.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="courses">Changes courses.</param>
    public MoodleCourseSkillCarrier(
        IContentDefinitionManager definitions,
        IContentManager contentManager,
        MoodleCourseWriter courses)
    {
        _definitions = definitions;
        _contentManager = contentManager;
        _courses = courses;
    }

    /// <inheritdoc />
    public string Kind => MoodleTables.CourseCompetencies;

    /// <inheritdoc />
    public int Order => MoodleStageOrder.Competencies;

    /// <inheritdoc />
    public async Task<IReadOnlyList<MoodleCarryPlan>> PlanAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken = default)
    {
        var competencies = await MoodleCompetencies.GetAsync(context.Source);
        var entries = await context.FindAsync(Kind, records.Select(record => record.Id), cancellationToken);
        var skills = await context.FindTargetsAsync(MoodleTables.Competencies, records.Select(record => record.Get("competencyid")), cancellationToken);
        var courses = await context.FindTargetsAsync(MoodleTables.Courses, records.Select(record => record.Get("courseid")), cancellationToken);
        var canEarn = (await _definitions.GetTypeDefinitionAsync(LearningConstants.ContentTypes.Course))?.Parts.Any(part => part.PartDefinition.Name == nameof(CompetenciesPart)) == true;
        var wanted = context.Answers.Get(MoodleCompetencyAnswers.Courses, MoodleCompetencyAnswers.Complete);
        var parts = new Dictionary<string, CompetenciesPart>(StringComparer.Ordinal);
        var plans = new List<MoodleCarryPlan>();

        foreach (var record in records)
        {
            var competencyId = record.Get("competencyid");
            var name = competencies.GetValueOrDefault(competencyId ?? string.Empty)?.Name ?? record.Get("idnumber");
            var plan = new MoodleCarryPlan(record) { GroupId = record.Get("courseid"), Label = name };

            plans.Add(plan);

            if (!context.Answers.Is(MoodleCompetencyAnswers.Competencies, MoodleCompetencyAnswers.Bring) || wanted == MoodleCompetencyAnswers.None)
            {
                plan.Skip(MoodleReasons.ChosenNot);
            }
            else if (!canEarn)
            {
                plan.Skip(MoodleReasons.FeatureOff, CertificationsConstants.Features.Competencies);
            }
            else if (competencyId is null || !skills.ContainsKey(competencyId) && !competencies.ContainsKey(competencyId))
            {
                plan.Skip(MoodleReasons.CompetencyUnnamed, name);
            }
            else if (wanted == MoodleCompetencyAnswers.Complete && record.Get("ruleoutcome") != OutcomeComplete)
            {
                plan.Skip(MoodleReasons.CompetencyNotEarned);
            }
            else if (MoodleCarryContext.HasParent(plan, courses, record.Get("courseid"), MoodleReasons.ParentNotBrought, out var course) &&
                MoodleCarryContext.HasParent(plan, skills, competencyId, MoodleReasons.ParentNotBrought, out var skill))
            {
                plan.SourceHash = MoodleHash.Of(course.Id, skill.Id);
                plan.State = skill.Id;
                plan.Target = new RecordRef(RecordKinds.ContentItem, course.Id);
                await PlanAsync(plan, entries.GetValueOrDefault(record.Id), parts);
            }
        }

        return plans;
    }

    /// <inheritdoc />
    public async Task CarryAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, CancellationToken cancellationToken = default)
    {
        foreach (var course in plans.Where(plan => plan.IsWrite).GroupBy(plan => plan.Target.Id))
        {
            await _courses.ChangeAsync(context, course.First().Record.Get("courseid"), course.Key, item => item.Alter<CompetenciesPart>(part =>
                part.SkillIds = [.. part.SkillIds.Concat(course.Select(plan => (string)plan.State)).Distinct(StringComparer.Ordinal)]), cancellationToken);

            foreach (var plan in course)
            {
                plan.TargetVersion = (string)plan.State;
            }
        }
    }

    private async Task PlanAsync(MoodleCarryPlan plan, ImportLedgerEntry entry, Dictionary<string, CompetenciesPart> parts)
    {
        var courseId = plan.Target.Id;

        if (!string.IsNullOrEmpty(courseId) && !parts.ContainsKey(courseId))
        {
            parts[courseId] = (await _contentManager.GetAsync(courseId, VersionOptions.Latest))?.GetOrCreate<CompetenciesPart>();
        }

        var has = !string.IsNullOrEmpty(courseId) && parts[courseId]?.SkillIds.Contains((string)plan.State) == true;
        var wasBrought = entry?.Target == plan.Target && entry.SourceHash == plan.SourceHash;

        plan.TargetVersion = has ? (string)plan.State : null;

        if (has)
        {
            plan.Settle(wasBrought ? ImportOutcome.Unchanged : ImportOutcome.Matched);
        }
        else if (wasBrought)
        {
            plan.Settle(ImportOutcome.Conflict, MoodleReasons.DeletedHere);
        }
        else
        {
            plan.Settle(ImportOutcome.Created);
        }
    }
}
