using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Archives;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Courses;
using CrestApps.OrchardCore.Records;
using OrchardCore;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Archive;

/// <summary>
/// Keeps one kind of content in the archive.
/// </summary>
internal sealed class MoodleArchiveCarrier : IMoodleRecordCarrier
{
    private readonly IMoodleArchiveReader _reader;
    private readonly IMoodleArchiveStore _store;
    private readonly MoodleArchiveBuilder _builder;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleArchiveCarrier"/> class.
    /// </summary>
    /// <param name="reader">Reads the content.</param>
    /// <param name="store">The archive.</param>
    /// <param name="builder">Makes the items.</param>
    public MoodleArchiveCarrier(
        IMoodleArchiveReader reader,
        IMoodleArchiveStore store,
        MoodleArchiveBuilder builder)
    {
        _reader = reader;
        _store = store;
        _builder = builder;
    }

    /// <inheritdoc />
    public string Kind => _reader.Kind;

    /// <inheritdoc />
    public int Order => MoodleStageOrder.Archive;

    /// <inheritdoc />
    public int BatchSize => 20;

    /// <inheritdoc />
    public bool CanRead(IMoodleRecordSource source)
        => _reader.CanRead(source);

    /// <inheritdoc />
    public IAsyncEnumerable<MoodleRecord> ReadAsync(MoodleCarryContext context, CancellationToken cancellationToken = default)
        => _reader.ReadAsync(context.Source, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<MoodleCarryPlan>> PlanAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken = default)
    {
        var rows = await MoodleArchiveRows.GetAsync(context.Source);
        var activities = await MoodleActivities.GetAsync(context.Source);
        var drafts = records.ToDictionary(record => record.Id, record => _reader.Build(record, rows), StringComparer.Ordinal);
        var entries = await context.FindAsync(Kind, drafts.Keys, cancellationToken);
        var courses = await context.FindTargetsAsync(MoodleTables.Courses, records.Select(GetCourseId), cancellationToken);
        var people = await context.FindTargetsAsync(MoodleTables.Users, drafts.Values.SelectMany(draft => draft.Posts).Select(post => post.PersonId), cancellationToken);
        var plans = new List<MoodleCarryPlan>();

        foreach (var record in records)
        {
            var draft = drafts[record.Id];
            var plan = new MoodleCarryPlan(record) { GroupId = GetCourseId(record), Label = draft.Title };

            plans.Add(plan);

            if (!context.Answers.Is(MoodleArchiveAnswers.Archive, MoodleArchiveAnswers.Keep))
            {
                plan.Skip(MoodleReasons.ChosenNot);
            }
            else if (MoodleCarryContext.HasParent(plan, courses, GetCourseId(record), MoodleReasons.ParentNotBrought, out var course))
            {
                var work = new MoodleArchiveWork(draft, course.Id, activities.GetValueOrDefault(record.Get("coursemoduleid") ?? record.Id)?.Name, people);
                var entry = entries.GetValueOrDefault(record.Id);
                var existing = entry is { Target.IsEmpty: false } ? await _store.FindByIdAsync(entry.Target.Id, cancellationToken) : null;

                plan.State = work;
                plan.SourceHash = MoodleArchiveBuilder.GetHash(work);
                plan.TargetVersion = existing is null ? null : MoodleArchiveBuilder.GetVersion(existing);
                plan.Compare(entry, plan.TargetVersion);

                if (plan.IsWrite)
                {
                    plan.Reason = new ImportReason(MoodleReasons.InArchive, []);
                }
            }

            AddPosts(plan, draft);
        }

        return plans;
    }

    /// <inheritdoc />
    public async Task CarryAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, CancellationToken cancellationToken = default)
    {
        foreach (var plan in plans.Where(plan => plan.IsWrite))
        {
            var work = (MoodleArchiveWork)plan.State;
            var isNew = plan.Outcome == ImportOutcome.Created;
            var item = isNew ? new MoodleArchiveItem { ItemId = IdGenerator.GenerateId() } : await _store.FindByIdAsync(plan.Target.Id, cancellationToken);
            var left = await _builder.FillAsync(item, work, context.Source, cancellationToken);

            if (isNew)
            {
                await _store.CreateAsync(item, cancellationToken);
            }
            else
            {
                await _store.UpdateAsync(item, cancellationToken);
            }

            if (left > 0)
            {
                plan.Reason = new ImportReason(MoodleReasons.InArchiveWithoutFiles, [$"{left}"]);
            }

            plan.Target = new RecordRef(MoodleTargetKinds.ArchiveItem, item.ItemId);
            plan.TargetVersion = MoodleArchiveBuilder.GetVersion(item);
            AddPosts(plan, work.Draft);
        }
    }

    private static string GetCourseId(MoodleRecord record)
        => record.Get("courseid") ?? record.Get("course");

    // Posts and comments go the way of what they belong to.
    private static void AddPosts(MoodleCarryPlan plan, MoodleArchiveDraft draft)
    {
        plan.Parts.Clear();

        foreach (var post in draft.Posts.Where(post => post.Row is not null))
        {
            plan.Parts.Add(new MoodleCarryPart(post.Row.Table, new MoodleCarryPlan(post.Row)
            {
                Outcome = plan.Outcome,
                Reason = plan.Reason,
                Target = plan.Target,
                TargetVersion = plan.TargetVersion,
                SourceHash = plan.SourceHash,
                GroupId = plan.GroupId,
                Label = plan.Label,
            }));
        }
    }
}
