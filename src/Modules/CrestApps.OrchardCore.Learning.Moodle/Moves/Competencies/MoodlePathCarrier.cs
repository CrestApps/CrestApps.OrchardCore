using System.Globalization;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Programs;
using CrestApps.OrchardCore.Learning.Programs.Models;
using CrestApps.OrchardCore.Learning.Programs.Services;
using CrestApps.OrchardCore.Records;
using OrchardCore.ContentManagement;
using OrchardCore.Title.Models;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Competencies;

/// <summary>
/// Makes a learning path of each template of learning plans: one set of courses for each competency, of which any course
/// will do.
/// </summary>
internal sealed class MoodlePathCarrier : IMoodleRecordCarrier
{
    private readonly IContentManager _contentManager;
    private readonly IEnumerable<ILearningPathImporter> _paths;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodlePathCarrier"/> class.
    /// </summary>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="paths">The learning paths. There are none while their feature is off.</param>
    public MoodlePathCarrier(
        IContentManager contentManager,
        IEnumerable<ILearningPathImporter> paths)
    {
        _contentManager = contentManager;
        _paths = paths;
    }

    /// <inheritdoc />
    public string Kind => MoodleTables.PlanTemplates;

    /// <inheritdoc />
    public int Order => MoodleStageOrder.LearningPlans;

    /// <inheritdoc />
    public async Task<IReadOnlyList<MoodleCarryPlan>> PlanAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken = default)
    {
        var templates = await MoodlePlanTemplates.GetAsync(context.Source);
        var entries = await context.FindAsync(Kind, records.Select(record => record.Id), cancellationToken);
        var courses = await context.FindTargetsAsync(MoodleTables.Courses, records.SelectMany(record => templates[record.Id].Sets).SelectMany(set => set.CourseIds), cancellationToken);
        var plans = new List<MoodleCarryPlan>();

        foreach (var record in records)
        {
            var template = templates[record.Id];
            var plan = new MoodleCarryPlan(record) { Label = template.Name };

            plans.Add(plan);

            if (!_paths.Any())
            {
                plan.Skip(MoodleReasons.FeatureOff, ProgramsConstants.Features.Paths);
            }
            else if (!context.Answers.Is(MoodleCompetencyAnswers.Plans, MoodleCompetencyAnswers.Bring))
            {
                plan.Skip(MoodleReasons.ChosenNot);
            }
            else if (!template.HasCourses)
            {
                plan.Skip(MoodleReasons.PlanWithoutCourses);
            }
            else if (!template.Sets.SelectMany(set => set.CourseIds).Any(courses.ContainsKey))
            {
                plan.Skip(MoodleReasons.ParentNotBrought);
            }
            else
            {
                await PlanAsync(plan, entries.GetValueOrDefault(record.Id), template, courses, cancellationToken);
            }
        }

        return plans;
    }

    /// <inheritdoc />
    public async Task CarryAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, CancellationToken cancellationToken = default)
    {
        foreach (var plan in plans.Where(plan => plan.IsWrite))
        {
            var isNew = plan.Outcome == ImportOutcome.Created;
            var item = isNew
                ? await _contentManager.NewAsync(ProgramsConstants.LearningPathContentType)
                : await _contentManager.GetAsync(plan.Target.Id, VersionOptions.DraftRequired);
            var wasPublished = !isNew && await _contentManager.HasPublishedVersionAsync(item);
            var sets = (List<LearningPathCourseSet>)plan.State;

            item.DisplayText = plan.Label;
            item.Alter<TitlePart>(part => part.Title = plan.Label);
            item.Alter<LearningPathPart>(part => part.Sets = sets);

            if (isNew)
            {
                await _contentManager.CreateAsync(item, VersionOptions.Draft);
            }
            else
            {
                await _contentManager.UpdateAsync(item);
            }

            if (wasPublished || isNew && plan.Reason is null && await HasOpenCourseAsync(sets))
            {
                await _contentManager.PublishAsync(item);
            }
            else
            {
                await _contentManager.SaveDraftAsync(item);
            }

            plan.Target = new RecordRef(RecordKinds.ContentItem, item.ContentItemId);
            plan.TargetVersion = GetVersion(item);
        }
    }

    private static string GetVersion(ContentItem item)
        => MoodleHash.Of(Describe(item.DisplayText, item.GetOrCreate<LearningPathPart>().Sets));

    private static IEnumerable<string> Describe(string name, IEnumerable<LearningPathCourseSet> sets)
        => sets.SelectMany(set => set.CourseIds.Prepend(set.Title)).Prepend(name);

    private async Task PlanAsync(MoodleCarryPlan plan, ImportLedgerEntry entry, MoodlePlanTemplate template, IReadOnlyDictionary<string, RecordRef> courses, CancellationToken cancellationToken)
    {
        List<LearningPathCourseSet> sets =
        [
            .. template.Sets
                .Select(set => (set.Competency, Ids: set.CourseIds.Where(courses.ContainsKey).Select(id => courses[id].Id).ToList()))
                .Where(set => set.Ids.Count > 0)
                .Select((set, index) => new LearningPathCourseSet
                {
                    Id = "competency-" + index,
                    Title = set.Competency,
                    // Moodle has no order in a plan.
                    Connector = index == 0 ? LearningPathConnector.Then : LearningPathConnector.And,
                    Join = LearningPathSetJoin.Any,
                    MinimumCount = 1,
                    CourseIds = set.Ids,
                }),
        ];

        plan.State = sets;
        plan.SourceHash = MoodleHash.Of(Describe(plan.Label, sets));

        if (entry is { Target.IsEmpty: false })
        {
            var item = await _contentManager.GetAsync(entry.Target.Id, VersionOptions.Latest);

            plan.TargetVersion = item is null ? null : GetVersion(item);
        }

        plan.Compare(entry, plan.TargetVersion);

        var left = template.Sets.Count - sets.Count;

        if (plan.Outcome == ImportOutcome.Created && plan.Record.Get("visible") == "0")
        {
            plan.Reason = new ImportReason(MoodleReasons.HiddenInMoodle, []);
        }
        else if (plan.IsWrite && left > 0)
        {
            plan.Reason = new ImportReason(MoodleReasons.PlanCompetenciesLeft, [left.ToString(CultureInfo.InvariantCulture)]);
        }
    }

    private async Task<bool> HasOpenCourseAsync(IEnumerable<LearningPathCourseSet> sets)
    {
        foreach (var courseId in sets.SelectMany(set => set.CourseIds).Distinct(StringComparer.Ordinal))
        {
            if (await _contentManager.GetAsync(courseId, VersionOptions.Published) is not null)
            {
                return true;
            }
        }

        return false;
    }
}
