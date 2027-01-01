using System.Security.Claims;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Core.Indexes;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Moodle.ContentTransfer;
using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.Entities;
using YesSql;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Courses;

/// <summary>
/// Carries the courses: each backup goes through the same import as a backup uploaded by hand, and the ledger gets an
/// outcome for the course, for each of its activities, and for what the importer says about it. Courses and their items
/// are drafts until the end of the run.
/// </summary>
internal sealed class MoodleCourseCarrier : IMoodleRecordCarrier
{
    private const int ImportIdLength = 26;

    private readonly IContentTransferImporter _importer;
    private readonly IMoodleSourceStore _sources;
    private readonly MoodleCourseItems _items;
    private readonly IContentManager _contentManager;
    private readonly ISession _session;
    private readonly MoodleCohortLinks _cohorts;
    private readonly IServiceProvider _services;
    private readonly CourseItemKindOptions _kinds;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleCourseCarrier"/> class.
    /// </summary>
    /// <param name="importer">Runs Bulk Import.</param>
    /// <param name="sources">The sources.</param>
    /// <param name="items">Finds what the importer made.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="session">The session.</param>
    /// <param name="cohorts">Tells which cohorts a course can be linked to.</param>
    /// <param name="services">The services the person who runs the move is read with.</param>
    /// <param name="kinds">The kinds of course items the site has.</param>
    /// <param name="stringLocalizer">The localizer of the importer's messages.</param>
    public MoodleCourseCarrier(
        IContentTransferImporter importer,
        IMoodleSourceStore sources,
        MoodleCourseItems items,
        IContentManager contentManager,
        ISession session,
        MoodleCohortLinks cohorts,
        IServiceProvider services,
        IOptions<CourseItemKindOptions> kinds,
        IStringLocalizer<MoodleFileFormatProvider> stringLocalizer)
    {
        _importer = importer;
        _sources = sources;
        _items = items;
        _contentManager = contentManager;
        _session = session;
        _cohorts = cohorts;
        _services = services;
        _kinds = kinds.Value;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public string Kind => MoodleTables.Courses;

    /// <inheritdoc />
    public int Order => MoodleStageOrder.Courses;

    /// <inheritdoc />
    public int BatchSize => 1; // One broken backup costs only itself, and a run can pause between two courses.

    /// <inheritdoc />
    public async Task<IReadOnlyList<MoodleCarryPlan>> PlanAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken = default)
    {
        var plans = new List<MoodleCarryPlan>();

        foreach (var record in records)
        {
            plans.Add(await PlanAsync(context, record, cancellationToken));
        }

        return plans;
    }

    /// <inheritdoc />
    public async Task CarryAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, CancellationToken cancellationToken = default)
    {
        foreach (var plan in plans.Where(plan => plan.IsWrite))
        {
            await ImportAsync(context, plan, (MoodleCourseWork)plan.State, cancellationToken);
        }
    }

    private async Task<MoodleCarryPlan> PlanAsync(MoodleCarryContext context, MoodleRecord record, CancellationToken cancellationToken)
    {
        var plan = new MoodleCarryPlan(record) { Label = record.Get("fullname") ?? record.Get("shortname") };
        var file = await FindFileAsync(context, record.Id, cancellationToken);
        var read = await context.Source.ReadCourseAsync(record.Id, cancellationToken);

        if (file is null || read?.Backup is null)
        {
            return plan.Fail(MoodleReasons.SourceUnreadable, read?.Error ?? MoodleBackupErrors.NoBackupFile);
        }

        var backup = read.Backup;
        var rows = await DescribeAsync(backup, context.Run.UserId);
        var found = await _items.FindAsync(rows.Where(row => row.ModuleId is not null).Select(row => backup.ActivitySource(row.ModuleId)).Append(backup.CourseSource), cancellationToken);
        var entry = (await context.FindAsync(Kind, [record.Id], cancellationToken)).GetValueOrDefault(record.Id);

        plan.SourceHash = file.Hash;

        if (entry is { Target.IsEmpty: false })
        {
            var course = await _contentManager.GetAsync(entry.Target.Id, VersionOptions.Latest);

            if (course is not null && entry.TargetVersion is null)
            {
                // Somebody imported it by hand before the move, and may have worked on it since.
                plan.Target = entry.Target;
                plan.Settle(ImportOutcome.Unchanged);
            }
            else
            {
                plan.TargetVersion = MoodleCourseItems.GetVersion(course);
                plan.Compare(entry, plan.TargetVersion);
            }
        }
        else if (found.TryGetValue(LearningSourceIndexProvider.Truncate(backup.CourseSource), out var courseId))
        {
            plan.Target = new RecordRef(RecordKinds.ContentItem, courseId);
            plan.Settle(ImportOutcome.Matched);
        }
        else
        {
            plan.Settle(ImportOutcome.Created);
        }

        plan.State = plan.IsWrite ? new MoodleCourseWork(backup, file, rows, await GetCategoryIdAsync(context, record, cancellationToken)) : null;
        plan.GroupId = record.Id;
        AddParts(plan, backup, rows, found, new Dictionary<int, string>());

        return plan;
    }

    // The rows of the import, where a cohort the course cannot be linked to is told before the import finds out.
    private async Task<IReadOnlyList<MoodleCourseRow>> DescribeAsync(MoodleBackup backup, string userId)
    {
        var rows = MoodleCourseRows.Describe(backup, null, S, kind => _kinds.Find(kind) is not null).ToArray();
        ClaimsPrincipal importer = null;

        for (var index = 0; index < rows.Length; index++)
        {
            if (MoodleCourseRows.FindCohortSync(backup, rows[index].Source) is not { } cohortSync)
            {
                continue;
            }

            importer ??= await LearningUserPrincipals.CreateAsync(_services, userId);

            if (await _cohorts.FindProblemAsync(backup, cohortSync, importer) is { } problem)
            {
                rows[index] = rows[index].ToFailed(problem.Value);
            }
        }

        return rows;
    }

    private async Task ImportAsync(MoodleCarryContext context, MoodleCarryPlan plan, MoodleCourseWork work, CancellationToken cancellationToken)
    {
        // What was read so far gives its connection back, as the import writes with connections of its own.
        await _session.SaveChangesAsync(cancellationToken);

        var existed = plan.Outcome == ImportOutcome.Updated;
        var result = await _importer.ImportAsync(
            new ContentTransferImportRequest
            {
                ImportId = MoodleHash.Of(context.Run.ItemId, plan.Record.Id)[..ImportIdLength],
                ContentType = LearningConstants.ContentTypes.Course,
                StoredFileName = work.File.StoredPath,
                UserId = context.Run.UserId,
                Configure = entry => entry.Put(new MoodleImportCategory { CategoryId = work.CategoryId }),
            },
            cancellationToken);

        plan.Parts.Clear();

        if (!result.IsCompleted)
        {
            _ = result.Error is null ? plan.Fail(MoodleReasons.CourseNotFinished) : plan.Fail(MoodleReasons.Refused, result.Error);

            return;
        }

        var found = await _items.FindAsync(work.Rows.Where(row => row.ModuleId is not null).Select(row => work.Backup.ActivitySource(row.ModuleId)).Append(work.Backup.CourseSource), cancellationToken);

        if (!found.TryGetValue(LearningSourceIndexProvider.Truncate(work.Backup.CourseSource), out var courseId))
        {
            plan.Target = default;
            plan.Fail(MoodleReasons.Refused, result.FailedRows.GetValueOrDefault(1));

            return;
        }

        plan.Target = new RecordRef(RecordKinds.ContentItem, courseId);
        plan.TargetVersion = MoodleCourseItems.GetVersion(await _contentManager.GetAsync(courseId, VersionOptions.Latest));
        plan.Settle(existed ? ImportOutcome.Updated : ImportOutcome.Created);
        AddParts(plan, work.Backup, work.Rows, found, result.FailedRows);
    }

    // The outcome of every activity and of everything the importer has to say, in the order of the backup.
    private static void AddParts(MoodleCarryPlan course, MoodleBackup backup, IReadOnlyList<MoodleCourseRow> rows, IReadOnlyDictionary<string, string> found, IReadOnlyDictionary<int, string> failed)
    {
        var notes = 0;

        foreach (var (index, row) in rows.Index().Skip(1))
        {
            var message = row.Message ?? failed.GetValueOrDefault(index + 1);

            if (row.ModuleId is null)
            {
                // What is hidden in Moodle stays a draft here, which the last stage says.
                if (message is not null && row.Kind != MoodleCourseRowKind.Hidden)
                {
                    notes++;
                    Add(MoodleLedgerKinds.CourseNotes, $"{course.Record.Id}:{notes}", null).Skip(row.Kind == MoodleCourseRowKind.NeedsAttention ? MoodleReasons.NeedsAttention : MoodleReasons.NotImported, message);
                }

                continue;
            }

            var activity = Add(MoodleTables.CourseModules, row.ModuleId, backup.FindActivity(row.ModuleId)?.Name);

            if (row.Kind == MoodleCourseRowKind.SkippedActivity)
            {
                activity.Skip(MoodleReasons.NotImported, message);
            }
            else if (found.TryGetValue(LearningSourceIndexProvider.Truncate(backup.ActivitySource(row.ModuleId)), out var itemId) && message is null)
            {
                activity.Target = new RecordRef(RecordKinds.ContentItem, itemId);
                activity.Settle(course.Outcome);
            }
            else if (message is null && course.Outcome == ImportOutcome.Created && course.Target.IsEmpty)
            {
                activity.Settle(ImportOutcome.Created);
            }
            else
            {
                activity.Fail(MoodleReasons.NotImported, message);
            }
        }

        foreach (var activity in backup.Activities.Where(activity => MoodleCourseRows.IsPartOfCourse(activity.ModuleName)))
        {
            var part = Add(MoodleTables.CourseModules, activity.ModuleId, activity.Name);

            part.Target = course.Target;
            part.Settle(ImportOutcome.Matched, MoodleReasons.PartOfCourse);
        }

        MoodleCarryPlan Add(string kind, string id, string label)
        {
            var plan = new MoodleCarryPlan(new MoodleRecord(kind, id, new Dictionary<string, string>())) { Label = label, GroupId = course.GroupId };

            course.Parts.Add(new MoodleCarryPart(kind, plan));

            return plan;
        }
    }

    private static async Task<string> GetCategoryIdAsync(MoodleCarryContext context, MoodleRecord record, CancellationToken cancellationToken)
        => record.Get("category") is { Length: > 0 } category
            ? (await context.FindTargetsAsync(MoodleTables.CourseCategories, [category], cancellationToken)).GetValueOrDefault(category).Id
            : null;

    private async Task<MoodleSourceFile> FindFileAsync(MoodleCarryContext context, string courseId, CancellationToken cancellationToken)
        => (await _sources.FindByIdAsync(context.SourceId, cancellationToken))?.Files
            .Where(file => file.Course?.Id == courseId)
            .MaxBy(file => file.Course.TakenUtc);
}
