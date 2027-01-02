using System.Globalization;
using System.Runtime.CompilerServices;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Courses;
using CrestApps.OrchardCore.Records;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Grades;

/// <summary>
/// Gives each course the weights and categories of its grade book in Moodle, and tells where its grades would differ.
/// </summary>
internal sealed class MoodleGradebookCarrier : IMoodleRecordCarrier
{
    private readonly IContentManager _contentManager;
    private readonly MoodleCourseWriter _courses;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleGradebookCarrier"/> class.
    /// </summary>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="courses">Changes courses.</param>
    public MoodleGradebookCarrier(IContentManager contentManager, MoodleCourseWriter courses)
    {
        _contentManager = contentManager;
        _courses = courses;
    }

    /// <inheritdoc />
    public string Kind => MoodleLedgerKinds.Gradebooks;

    /// <inheritdoc />
    public int Order => MoodleStageOrder.Gradebooks;

    /// <inheritdoc />
    public int BatchSize => 1;

    /// <inheritdoc />
    public bool CanRead(IMoodleRecordSource source)
        => source.Tables.Contains(MoodleTables.GradeItems);

    /// <inheritdoc />
    public async IAsyncEnumerable<MoodleRecord> ReadAsync(MoodleCarryContext context, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var books = await MoodleGradeBooks.GetAsync(context.Source);

        await foreach (var course in context.Source.ReadAsync(MoodleTables.Courses, cancellationToken))
        {
            if (books.GetItems(course.Id).Any(item => !item.IsCourse && item.HasPoints))
            {
                yield return course;
            }
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<MoodleCarryPlan>> PlanAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken = default)
    {
        var entries = await context.FindAsync(Kind, records.Select(record => record.Id), cancellationToken);
        var courses = await context.FindTargetsAsync(MoodleTables.Courses, records.Select(record => record.Id), cancellationToken);
        var plans = new List<MoodleCarryPlan>();

        foreach (var record in records)
        {
            var plan = new MoodleCarryPlan(record) { GroupId = record.Id, Label = record.Get("fullname") ?? record.Get("shortname") };

            plans.Add(plan);

            if (MoodleCarryContext.HasParent(plan, courses, record.Id, MoodleReasons.ParentNotBrought, out var course))
            {
                await PlanAsync(context, plan, entries.GetValueOrDefault(record.Id), course.Id, cancellationToken);
            }
        }

        return plans;
    }

    /// <inheritdoc />
    public async Task CarryAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, CancellationToken cancellationToken = default)
    {
        foreach (var plan in plans.Where(plan => plan.IsWrite))
        {
            var work = (MoodleGradebookWork)plan.State;

            foreach (var (gradeItemId, itemId) in work.Items)
            {
                var (weight, categoryId) = work.Plan.Items[gradeItemId];

                if (await GetPartAsync(itemId) is { } part && (part.Weight != weight || part.GradeCategoryId != categoryId))
                {
                    await _courses.ChangeItemAsync(itemId, item => item.Alter<CourseItemPart>(part =>
                    {
                        part.Weight = weight;
                        part.GradeCategoryId = categoryId;
                    }));
                }
            }

            if (work.Plan.Categories.Count > 0 || (await GetCategoriesAsync(plan.Target.Id)).Count > 0)
            {
                await _courses.ChangeAsync(context, plan.Record.Id, plan.Target.Id, course => course.Alter<CoursePart>(part => part.GradeCategories = [.. work.Plan.Categories]), cancellationToken);
            }

            plan.TargetVersion = await GetVersionAsync(plan.Target.Id, work.Items.Values);
        }
    }

    private async Task PlanAsync(MoodleCarryContext context, MoodleCarryPlan plan, ImportLedgerEntry entry, string courseId, CancellationToken cancellationToken)
    {
        var books = await MoodleGradeBooks.GetAsync(context.Source);
        var grading = MoodleGradePlanner.Plan(books.GetCategories(plan.Record.Id), books.GetItems(plan.Record.Id));
        var brought = await GetBroughtAsync(context, grading.Items.Keys, cancellationToken);
        var difference = (await MoodleGradeComparer.GetAsync(context.Source)).Compare(plan.Record.Id, grading, brought.Keys.ToHashSet(StringComparer.Ordinal));
        var items = brought.Where(pair => pair.Value is not null).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);

        plan.State = new MoodleGradebookWork(grading, items);
        plan.SourceHash = MoodleHash.Of(
        [
            .. grading.Categories.SelectMany(Describe),
            .. grading.Items.Where(pair => brought.ContainsKey(pair.Key)).OrderBy(pair => pair.Key, StringComparer.Ordinal).SelectMany(pair => (string[])[pair.Key, Format(pair.Value.Weight), pair.Value.CategoryId]),
        ]);

        if (courseId is null)
        {
            plan.Settle(ImportOutcome.Created);
        }
        else
        {
            plan.TargetVersion = await GetVersionAsync(courseId, items.Values);

            if (entry is not { Target.IsEmpty: false } && await HasGradingAsync(courseId, items.Values))
            {
                // The course was here before the move, and somebody worked on how it is graded.
                plan.Settle(ImportOutcome.Conflict, MoodleReasons.GradedHere);
            }
            else
            {
                plan.Compare(entry, plan.TargetVersion);
            }

            plan.Target = new RecordRef(RecordKinds.ContentItem, courseId);
        }

        if (difference.People > 0 && plan.Reason is null)
        {
            plan.Settle(plan.Outcome, MoodleReasons.GradesDiffer, Count(difference.People), Format(difference.Largest));
        }

        AddNotes(plan, grading, difference, books, brought);
    }

    // One row for each thing that makes the grades differ, so it can be looked up and worked through.
    private static void AddNotes(MoodleCarryPlan plan, MoodleGradePlan grading, MoodleGradeDifference difference, MoodleGradeBooks books, Dictionary<string, string> brought)
    {
        IEnumerable<ImportReason> reasons =
        [
            .. grading.Gaps,
            .. grading.Items
                .Where(pair => pair.Value.Weight > 0 && !brought.ContainsKey(pair.Key))
                .Select(pair => new ImportReason(MoodleReasons.GradeItemMissing, [books.Find(pair.Key).Name])),
            .. difference.Missing > 0 ? [new ImportReason(MoodleReasons.GradeMissing, [Count(difference.Missing)])] : Array.Empty<ImportReason>(),
            .. difference.Overridden > 0 ? [new ImportReason(MoodleReasons.GradeOverridden, [Count(difference.Overridden)])] : Array.Empty<ImportReason>(),
        ];

        foreach (var (index, reason) in reasons.Index())
        {
            var note = new MoodleCarryPlan(new MoodleRecord(MoodleLedgerKinds.GradingNotes, $"{plan.Record.Id}:{index + 1}", new Dictionary<string, string>())) { Label = plan.Label, GroupId = plan.GroupId };

            plan.Parts.Add(new MoodleCarryPart(MoodleLedgerKinds.GradingNotes, note.Skip(reason.Code, reason.Values)));
        }
    }

    // The items that are there here, with their id, which a dry run has none of yet.
    private static async Task<Dictionary<string, string>> GetBroughtAsync(MoodleCarryContext context, ICollection<string> gradeItemIds, CancellationToken cancellationToken)
        => (await context.FindTargetsAsync(MoodleTables.GradeItems, gradeItemIds, cancellationToken)).ToDictionary(pair => pair.Key, pair => pair.Value.Id, StringComparer.Ordinal);

    private async Task<string> GetVersionAsync(string courseId, IEnumerable<string> itemIds)
    {
        if (await _contentManager.GetAsync(courseId, VersionOptions.Latest) is null)
        {
            return null;
        }

        var values = new List<string>((await GetCategoriesAsync(courseId)).SelectMany(Describe));

        foreach (var itemId in itemIds.Order(StringComparer.Ordinal))
        {
            var part = await GetPartAsync(itemId);

            values.AddRange([itemId, part is null ? null : Format(part.Weight), part?.GradeCategoryId]);
        }

        return MoodleHash.Of(values);
    }

    private async Task<bool> HasGradingAsync(string courseId, IEnumerable<string> itemIds)
    {
        if ((await GetCategoriesAsync(courseId)).Count > 0)
        {
            return true;
        }

        foreach (var itemId in itemIds)
        {
            if (await GetPartAsync(itemId) is { } part && part.Weight != 1)
            {
                return true;
            }
        }

        return false;
    }

    private async Task<IList<GradeCategory>> GetCategoriesAsync(string courseId)
        => (await _contentManager.GetAsync(courseId, VersionOptions.Latest))?.TryGet<CoursePart>(out var part) == true ? part.GradeCategories ?? [] : [];

    private async Task<CourseItemPart> GetPartAsync(string itemId)
        => (await _contentManager.GetAsync(itemId, VersionOptions.Latest))?.TryGet<CourseItemPart>(out var part) == true ? part : null;

    private static string[] Describe(GradeCategory category)
        => [category.Id, category.Name, Format(category.Weight), category.DropLowest.ToString(CultureInfo.InvariantCulture)];

    private static string Count(int count)
        => count.ToString(CultureInfo.InvariantCulture);

    private static string Format(decimal value)
        => value.ToString("0.##", CultureInfo.InvariantCulture);
}
