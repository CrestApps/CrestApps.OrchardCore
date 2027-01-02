using System.Globalization;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Coursework;
using CrestApps.OrchardCore.Learning.Coursework.Models;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Moodle.ContentTransfer;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Courses;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.Lists.Models;
using OrchardCore.Title.Models;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Grades;

/// <summary>
/// Finds what each graded item of Moodle is here. Items without an activity become coursework that a teacher signs off.
/// </summary>
internal sealed class MoodleGradeItemCarrier : IMoodleRecordCarrier
{
    private const string SectionId = "graded-by-hand";
    private const decimal ScalePoints = 100;

    private readonly IContentManager _contentManager;
    private readonly MoodleCourseWriter _courses;
    private readonly CourseItemKindOptions _kinds;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleGradeItemCarrier"/> class.
    /// </summary>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="courses">Changes courses.</param>
    /// <param name="kinds">The kinds of course items the site has.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public MoodleGradeItemCarrier(IContentManager contentManager, MoodleCourseWriter courses, IOptions<CourseItemKindOptions> kinds, IStringLocalizer<MoodleGradeItemCarrier> stringLocalizer)
    {
        _contentManager = contentManager;
        _courses = courses;
        _kinds = kinds.Value;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public string Kind => MoodleTables.GradeItems;

    /// <inheritdoc />
    public int Order => MoodleStageOrder.GradeItems;

    /// <inheritdoc />
    public async Task<IReadOnlyList<MoodleCarryPlan>> PlanAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken = default)
    {
        var books = await MoodleGradeBooks.GetAsync(context.Source);
        var items = records.Select(record => books.Find(record.Id)).ToList();
        var entries = await context.FindAsync(Kind, items.Select(item => item.Id), cancellationToken);
        var courses = await context.FindTargetsAsync(MoodleTables.Courses, items.Select(item => item.CourseId), cancellationToken);
        var activities = await context.FindTargetsAsync(MoodleTables.CourseModules, items.Select(item => item.ActivityId), cancellationToken);
        var plans = new List<MoodleCarryPlan>();

        foreach (var (record, item) in records.Zip(items))
        {
            var plan = new MoodleCarryPlan(record) { GroupId = item.CourseId, Label = item.Name };

            plans.Add(plan);

            if (!MoodleCarryContext.HasParent(plan, courses, item.CourseId, MoodleReasons.ParentNotBrought, out var course))
            {
                continue;
            }

            if (item.IsCourse || item.IsCategory)
            {
                plan.Target = course;
                plan.Settle(ImportOutcome.Matched, MoodleReasons.PartOfCourse);
            }
            else if (!item.IsManual)
            {
                if (MoodleCarryContext.HasParent(plan, activities, item.ActivityId, MoodleReasons.ActivityNotBrought, out var activity))
                {
                    plan.Target = activity;
                    plan.Settle(ImportOutcome.Matched, MoodleReasons.PartOfActivity);
                }
            }
            else
            {
                await PlanManualAsync(context, plan, item, course.Id, entries.GetValueOrDefault(item.Id));
            }
        }

        return plans;
    }

    /// <inheritdoc />
    public async Task CarryAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, CancellationToken cancellationToken = default)
    {
        foreach (var course in plans.Where(plan => plan.IsWrite).GroupBy(plan => plan.GroupId, StringComparer.Ordinal))
        {
            var created = new List<string>();
            var courseId = (await context.FindTargetsAsync(MoodleTables.Courses, [course.Key], cancellationToken))[course.Key].Id;

            foreach (var plan in course)
            {
                var item = (MoodleGradeItem)plan.State;

                if (plan.Outcome == ImportOutcome.Updated)
                {
                    await _courses.ChangeItemAsync(plan.Target.Id, content => Apply(content, item));
                }
                else
                {
                    var content = await CreateAsync(context, courseId, item);

                    plan.Target = new RecordRef(RecordKinds.ContentItem, content.ContentItemId);
                    created.Add(content.ContentItemId);
                }

                plan.TargetVersion = MoodleCourseItems.GetVersion(await _contentManager.GetAsync(plan.Target.Id, VersionOptions.Latest));
            }

            if (created.Count > 0)
            {
                await _courses.ChangeAsync(context, course.Key, courseId, content => AddToOutline(content, created), cancellationToken);
            }
        }
    }

    private async Task PlanManualAsync(MoodleCarryContext context, MoodleCarryPlan plan, MoodleGradeItem item, string courseId, ImportLedgerEntry entry)
    {
        switch (context.Answers.Get(MoodleGradeAnswers.Manual))
        {
            case MoodleGradeAnswers.Leave:
                plan.Skip(MoodleReasons.ChosenNot);

                return;

            case not MoodleGradeAnswers.SignOff:
                plan.Skip(MoodleReasons.Unanswered);

                return;
        }

        if (!item.HasPoints)
        {
            plan.Skip(MoodleReasons.NotGraded);

            return;
        }

        if (_kinds.Find(CourseworkConstants.CourseworkKind) is null)
        {
            plan.Skip(MoodleReasons.FeatureOff, MoodleCourseRows.FeatureName("assign", S));

            return;
        }

        plan.State = item;
        plan.SourceHash = MoodleHash.Of(courseId, item.Name, GetPoints(item).ToString(CultureInfo.InvariantCulture), item.PassPercent?.ToString(CultureInfo.InvariantCulture));

        var current = entry is { Target.IsEmpty: false } ? MoodleCourseItems.GetVersion(await _contentManager.GetAsync(entry.Target.Id, VersionOptions.Latest)) : null;

        plan.TargetVersion = current;
        plan.Compare(entry, current);
    }

    private async Task<ContentItem> CreateAsync(MoodleCarryContext context, string courseId, MoodleGradeItem item)
    {
        var content = await _contentManager.NewAsync(CourseworkConstants.ContentTypes.Coursework);
        var course = await _contentManager.GetAsync(courseId, VersionOptions.Latest);

        content.Owner = course.Owner;
        content.Author = course.Author;
        content.Alter<ContainedPart>(part =>
        {
            part.ListContentItemId = course.ContentItemId;
            part.ListContentType = course.ContentType;
        });
        content.Alter<CourseworkPart>(part => part.SubmissionType = CourseworkSubmissionType.SignOff);
        content.Alter<CourseItemPart>(part =>
        {
            part.CompletionMode = CompletionModes.Graded;
            part.Gradable = true;
            part.SourceIdentifier = $"{context.Run.SourceSystem}:course:{item.CourseId}:grade:{item.Id}";
        });
        Apply(content, item);

        await _contentManager.CreateAsync(content, course.Published ? VersionOptions.Published : VersionOptions.Draft);

        return content;
    }

    private static void Apply(ContentItem content, MoodleGradeItem item)
    {
        content.DisplayText = item.Name;
        content.Alter<TitlePart>(part => part.Title = item.Name);
        content.Alter<CourseworkPart>(part => part.MaxPoints = GetPoints(item));
        content.Alter<CourseItemPart>(part => part.PassMark = item.PassPercent);
    }

    private static decimal GetPoints(MoodleGradeItem item)
        => item.IsScale ? ScalePoints : item.Maximum - item.Minimum;

    // Moodle asks for none of them to complete the course, so they are optional, in a section of their own at the end.
    private void AddToOutline(ContentItem course, List<string> itemIds)
        => course.Alter<CourseOutlinePart>(part =>
        {
            var section = part.Sections.FirstOrDefault(section => section.Id == SectionId);

            if (section is null)
            {
                section = new CourseSection { Id = SectionId, Title = S["Graded by your teacher"].Value };
                part.Sections.Add(section);
            }

            foreach (var itemId in itemIds)
            {
                section.Items.Add(new CourseOutlineItem { ContentItemId = itemId, Required = false });
            }
        });
}
