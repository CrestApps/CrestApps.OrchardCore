using System.Runtime.CompilerServices;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Courses;

/// <summary>
/// Carries the course categories, each under the one it is under in Moodle.
/// </summary>
internal sealed class MoodleCategoryCarrier : IMoodleRecordCarrier
{
    private readonly CourseCategoryService _categories;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleCategoryCarrier"/> class.
    /// </summary>
    /// <param name="categories">The course categories.</param>
    public MoodleCategoryCarrier(CourseCategoryService categories)
    {
        _categories = categories;
    }

    /// <inheritdoc />
    public string Kind => MoodleTables.CourseCategories;

    /// <inheritdoc />
    public int Order => MoodleStageOrder.Categories;

    /// <inheritdoc />
    public int BatchSize => 1; // A category needs the one above it, so they are made one after another.

    /// <inheritdoc />
    public async IAsyncEnumerable<MoodleRecord> ReadAsync(MoodleCarryContext context, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var all = await GetAllAsync(context.Source);

        foreach (var record in all.OrderBy(record => record.GetNumber("depth")).ThenBy(record => record.GetNumber("sortorder")).ThenBy(record => long.TryParse(record.Id, out var id) ? id : 0))
        {
            cancellationToken.ThrowIfCancellationRequested();

            yield return record;
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<MoodleCarryPlan>> PlanAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken = default)
    {
        var all = await GetAllAsync(context.Source);
        var ids = records.Select(record => record.Id).Concat(records.Select(GetParentId));
        var entries = await context.FindAsync(Kind, ids, cancellationToken);

        var plans = new List<MoodleCarryPlan>();

        foreach (var record in records)
        {
            plans.Add(await PlanAsync(context, record, all, entries));
        }

        return plans;
    }

    /// <inheritdoc />
    public async Task CarryAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, CancellationToken cancellationToken = default)
    {
        foreach (var plan in plans.Where(plan => plan.IsWrite))
        {
            var (parentId, name) = ((string ParentId, string Name))plan.State;
            var id = plan.Outcome == ImportOutcome.Updated
                ? await _categories.RenameAsync(plan.Target.Id, name) ? plan.Target.Id : null
                : await _categories.AddAsync(parentId, name);

            if (id is null)
            {
                plan.Target = default;
                plan.Fail(MoodleReasons.ParentNotBrought);

                continue;
            }

            plan.Target = new RecordRef(MoodleTargetKinds.CourseCategory, id);
            plan.TargetVersion = MoodleHash.Of(name);
        }
    }

    private static Task<IReadOnlyList<MoodleRecord>> GetAllAsync(IMoodleRecordSource source)
        => source.RememberAsync<IReadOnlyList<MoodleRecord>>("categories", async source =>
        {
            var records = new Dictionary<string, MoodleRecord>(StringComparer.Ordinal);

            await foreach (var record in source.ReadAsync(MoodleTables.CourseCategories))
            {
                records.TryAdd(record.Id, record);
            }

            return [.. records.Values];
        });

    // A backup does not say which category is above. A whole site says 0 at the top.
    private static string GetParentId(MoodleRecord record)
        => record.Get("parent") is { Length: > 0 } parent && parent != "0" ? parent : null;

    private static string GetName(MoodleRecord record)
        => string.IsNullOrWhiteSpace(record.Get("name")) ? record.Id : record.Get("name").Trim();

    // Moodle allows two categories with one name side by side. The second gets a number, so they stay two.
    private static string GetNameHere(MoodleRecord record, IReadOnlyList<MoodleRecord> all)
    {
        var name = GetName(record);
        var before = all.Count(other => GetParentId(other) == GetParentId(record) &&
            string.Equals(GetName(other), name, StringComparison.OrdinalIgnoreCase) &&
            IsBefore(other.Id, record.Id));

        return before == 0 ? name : $"{name} ({before + 1})";
    }

    private static bool IsBefore(string id, string other)
        => long.TryParse(id, out var left) && long.TryParse(other, out var right) ? left < right : string.CompareOrdinal(id, other) < 0;

    private async Task<MoodleCarryPlan> PlanAsync(MoodleCarryContext context, MoodleRecord record, IReadOnlyList<MoodleRecord> all, IReadOnlyDictionary<string, ImportLedgerEntry> entries)
    {
        var name = GetNameHere(record, all);
        var plan = new MoodleCarryPlan(record) { Label = name, SourceHash = MoodleHash.Of(name) };

        if (await _categories.GetTaxonomyIdAsync() is null)
        {
            return plan.Skip(MoodleReasons.FeatureOff, LearningConstants.Features.CourseCategories);
        }

        var tree = await _categories.GetTreeAsync();
        var parentId = context.Answers.Get(MoodleCourseAnswers.ParentCategory, MoodleCourseAnswers.Top);

        if (parentId == MoodleCourseAnswers.Top)
        {
            parentId = null;
        }

        if (GetParentId(record) is { } above)
        {
            if (!entries.TryGetValue(above, out var parent) || parent.Outcome is ImportOutcome.NotCarried or ImportOutcome.Failed)
            {
                return plan.Skip(MoodleReasons.ParentNotBrought);
            }

            if (parent.Target.IsEmpty)
            {
                // A dry run that would make the one above would make this one too.
                return plan.Settle(ImportOutcome.Created);
            }

            parentId = parent.Target.Id;
        }

        plan.State = (parentId, name);

        if (entries.TryGetValue(record.Id, out var entry) && !entry.Target.IsEmpty)
        {
            if (entry.TargetVersion is null && tree.Find(entry.Target.Id) is not null)
            {
                // It was here before the move, so its name stays.
                plan.Target = entry.Target;

                return plan.Settle(ImportOutcome.Unchanged);
            }

            plan.TargetVersion = tree.Find(entry.Target.Id) is { } known ? MoodleHash.Of(known.Name) : null;

            return plan.Compare(entry, plan.TargetVersion);
        }

        if (tree.ChildrenOf(parentId).FirstOrDefault(category => string.Equals(category.Name?.Trim(), name, StringComparison.OrdinalIgnoreCase)) is { } same)
        {
            plan.Target = new RecordRef(MoodleTargetKinds.CourseCategory, same.Id);

            return plan.Settle(ImportOutcome.Matched);
        }

        return plan.Settle(ImportOutcome.Created);
    }
}
