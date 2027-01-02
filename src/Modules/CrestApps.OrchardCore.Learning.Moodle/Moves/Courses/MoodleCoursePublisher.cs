using System.Globalization;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Attempts;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Grades;
using CrestApps.OrchardCore.Records;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Courses;

/// <summary>
/// Publishes the courses at the end of a run, with their items, once everything about them is there.
/// </summary>
internal sealed class MoodleCoursePublisher : IMoodleRecordCarrier
{
    private const int PageSize = 500;

    private readonly IContentManager _contentManager;
    private readonly MoodleCourseWriter _courses;
    private readonly MoodleSurveyItems _surveys;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleCoursePublisher"/> class.
    /// </summary>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="courses">Changes courses.</param>
    /// <param name="surveys">The quizzes and surveys.</param>
    public MoodleCoursePublisher(
        IContentManager contentManager,
        MoodleCourseWriter courses,
        MoodleSurveyItems surveys)
    {
        _contentManager = contentManager;
        _courses = courses;
        _surveys = surveys;
    }

    /// <inheritdoc />
    public string Kind => MoodleLedgerKinds.PublishedCourses;

    /// <inheritdoc />
    public int Order => MoodleStageOrder.PublishedCourses;

    /// <inheritdoc />
    public int BatchSize => 1;

    /// <inheritdoc />
    public bool CanRead(IMoodleRecordSource source)
        => source.Tables.Contains(MoodleTables.Courses);

    /// <inheritdoc />
    public IAsyncEnumerable<MoodleRecord> ReadAsync(MoodleCarryContext context, CancellationToken cancellationToken = default)
        => context.Source.ReadAsync(MoodleTables.Courses, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<MoodleCarryPlan>> PlanAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken = default)
    {
        var courses = await context.FindTargetsAsync(MoodleTables.Courses, records.Select(record => record.Id), cancellationToken);
        var plans = new List<MoodleCarryPlan>();

        foreach (var record in records)
        {
            var plan = new MoodleCarryPlan(record) { Label = record.Get("fullname") ?? record.Get("shortname") };

            plans.Add(plan);

            if (!MoodleCarryContext.HasParent(plan, courses, record.Id, MoodleReasons.ParentNotBrought, out var course))
            {
                continue;
            }

            await PlanAsync(context, plan, course.Id, cancellationToken);
        }

        return plans;
    }

    /// <inheritdoc />
    public async Task CarryAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, CancellationToken cancellationToken = default)
    {
        foreach (var plan in plans.Where(plan => plan.IsWrite))
        {
            // The items first, so nobody sees a course with items that are not there yet.
            foreach (var itemId in (IReadOnlyList<string>)plan.State)
            {
                if (await _surveys.FindAsync(itemId, cancellationToken) is { } survey)
                {
                    // Nobody can answer a quiz or a survey that has no published questions.
                    await _surveys.PublishAsync(survey, context.Run.UserId, withChanges: false, cancellationToken);
                }

                if (await _contentManager.GetAsync(itemId, VersionOptions.Latest) is { Published: false } item)
                {
                    await _contentManager.PublishAsync(item);
                }
            }

            await _courses.PublishAsync(context, plan.Record.Id, plan.Target.Id, cancellationToken);
        }
    }

    private async Task PlanAsync(MoodleCarryContext context, MoodleCarryPlan plan, string courseId, CancellationToken cancellationToken)
    {
        var answer = context.Answers.Get(MoodleCourseAnswers.Publish, MoodleCourseAnswers.Complete);
        var activities = await GetActivitiesAsync(context, plan.Record.Id, cancellationToken);

        if (answer == MoodleCourseAnswers.None)
        {
            plan.Skip(MoodleReasons.ChosenNot);

            return;
        }

        if (plan.Record.Get("visible") == "0")
        {
            plan.Skip(MoodleReasons.HiddenInMoodle);

            return;
        }

        var infos = await MoodleActivities.GetAsync(context.Source);
        var missing = activities.Count(activity => activity.Value is null && !context.Answers.Is(MoodleCourseAnswers.ActivityPrefix + infos.GetValueOrDefault(activity.Key)?.Type, MoodleCourseAnswers.Leave));

        if (answer == MoodleCourseAnswers.Complete && missing > 0)
        {
            plan.Skip(MoodleReasons.PartsMissing, missing.ToString(CultureInfo.InvariantCulture));

            return;
        }

        if (courseId is null)
        {
            plan.Settle(ImportOutcome.Created);

            return;
        }

        var course = await _contentManager.GetAsync(courseId, VersionOptions.Latest);

        if (course is null)
        {
            plan.Skip(MoodleReasons.DeletedHere);

            return;
        }

        plan.Target = new RecordRef(RecordKinds.ContentItem, courseId);
        plan.GroupId = plan.Record.Id;

        // An activity that is hidden in Moodle stays a draft.
        plan.State = (IReadOnlyList<string>)
        [
            .. activities.Where(activity => activity.Value is not null && !(infos.GetValueOrDefault(activity.Key)?.IsHidden ?? false)).Select(activity => activity.Value),
            .. await GetManualItemsAsync(context, plan.Record.Id, cancellationToken),
        ];
        plan.Settle(course.Published ? ImportOutcome.Unchanged : ImportOutcome.Created);
    }

    // The coursework made of grades without an activity.
    private static async Task<IEnumerable<string>> GetManualItemsAsync(MoodleCarryContext context, string courseId, CancellationToken cancellationToken)
    {
        var books = await MoodleGradeBooks.GetAsync(context.Source);

        return (await context.FindTargetsAsync(MoodleTables.GradeItems, books.GetItems(courseId).Where(item => item.IsManual).Select(item => item.Id), cancellationToken)).Values.Select(target => target.Id);
    }

    // What each activity of the course became, or null for one that did not come along.
    private static async Task<Dictionary<string, string>> GetActivitiesAsync(MoodleCarryContext context, string courseId, CancellationToken cancellationToken)
    {
        var activities = new Dictionary<string, string>(StringComparer.Ordinal);
        var modules = (await MoodleActivities.GetAsync(context.Source)).Where(pair => pair.Value.CourseId == courseId).Select(pair => pair.Key);

        foreach (var batch in modules.Chunk(PageSize))
        {
            foreach (var (id, entry) in await context.FindAsync(MoodleTables.CourseModules, batch, cancellationToken))
            {
                activities[id] = entry.Outcome is ImportOutcome.NotCarried or ImportOutcome.Failed ? null : entry.Target.Id ?? string.Empty;
            }
        }

        return activities;
    }
}
