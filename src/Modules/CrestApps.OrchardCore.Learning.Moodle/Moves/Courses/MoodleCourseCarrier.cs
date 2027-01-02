using System.Security.Claims;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Core.Indexes;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Moodle.ContentTransfer;
using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Addresses;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Attempts;
using CrestApps.OrchardCore.Learning.Moodle.Moves.People;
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
    private readonly MoodleCourseBackups _backups;
    private readonly MoodleCourseItems _items;
    private readonly IContentManager _contentManager;
    private readonly ISession _session;
    private readonly MoodleCohortLinks _cohorts;
    private readonly MoodleMover _mover;
    private readonly MoodleSurveyItems _surveys;
    private readonly CourseItemKindOptions _kinds;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleCourseCarrier"/> class.
    /// </summary>
    /// <param name="importer">Runs Bulk Import.</param>
    /// <param name="backups">The backups of the courses.</param>
    /// <param name="items">Finds what the importer made.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="session">The session.</param>
    /// <param name="cohorts">Tells which cohorts a course can be linked to.</param>
    /// <param name="mover">The person who runs the move.</param>
    /// <param name="surveys">The questions of quizzes and surveys.</param>
    /// <param name="kinds">The kinds of course items the site has.</param>
    /// <param name="stringLocalizer">The localizer of the importer's messages.</param>
    public MoodleCourseCarrier(
        IContentTransferImporter importer,
        MoodleCourseBackups backups,
        MoodleCourseItems items,
        IContentManager contentManager,
        ISession session,
        MoodleCohortLinks cohorts,
        MoodleMover mover,
        MoodleSurveyItems surveys,
        IOptions<CourseItemKindOptions> kinds,
        IStringLocalizer<MoodleFileFormatProvider> stringLocalizer)
    {
        _importer = importer;
        _backups = backups;
        _items = items;
        _contentManager = contentManager;
        _session = session;
        _cohorts = cohorts;
        _mover = mover;
        _surveys = surveys;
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
        foreach (var plan in plans)
        {
            // A course that stays as it is may have activities to import.
            if (plan.State is MoodleCourseWork work)
            {
                await ImportAsync(context, plan, work, cancellationToken);
            }
        }
    }

    private async Task<MoodleCarryPlan> PlanAsync(MoodleCarryContext context, MoodleRecord record, CancellationToken cancellationToken)
    {
        var plan = new MoodleCarryPlan(record) { Label = record.Get("fullname") ?? record.Get("shortname") };
        var read = await context.Source.ReadCourseAsync(record.Id, cancellationToken);

        if (read?.Backup is null)
        {
            return plan.Fail(MoodleReasons.SourceUnreadable, read?.Error ?? MoodleBackupErrors.NoBackupFile);
        }

        var backup = read.Backup;
        var rows = await DescribeAsync(backup, context.Run.UserId);
        var found = await _items.FindAsync(rows.Where(row => row.ModuleId is not null).Select(row => backup.ActivitySource(row.ModuleId)).Append(backup.CourseSource), cancellationToken);
        var entry = (await context.FindAsync(Kind, [record.Id], cancellationToken)).GetValueOrDefault(record.Id);

        var isFollowed = false;

        plan.SourceHash = MoodleContentHash.OfCourse(backup);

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
                isFollowed = true;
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

        plan.GroupId = record.Id;
        plan.Aliases = MoodleAddressNames.OfCourse(backup);

        var entries = isFollowed
            ? await context.FindAsync(MoodleTables.CourseModules, rows.Select(row => row.ModuleId), cancellationToken)
            : null;
        var versions = await _items.GetItemVersionsAsync(entries?.Values.Select(activity => activity.Target.Id) ?? [], cancellationToken);

        new MoodleCourseParts(plan, backup, rows).Plan(found, entries, versions);

        if (plan.IsWrite || plan.Parts.Any(part => part.Plan.IsWrite))
        {
            plan.State = new MoodleCourseWork(backup, rows, await GetCategoryIdAsync(context, record, cancellationToken), GetKept(plan, backup));
        }

        return plan;
    }

    // What did not change in Moodle stays as it is here, and so does what somebody changed or deleted here.
    private static List<string> GetKept(MoodleCarryPlan course, MoodleBackup backup)
    {
        var kept = course.Parts
            .Where(part => part.Kind == MoodleTables.CourseModules && part.Plan.Outcome is ImportOutcome.Unchanged or ImportOutcome.Matched or ImportOutcome.Conflict)
            .Select(part => backup.ActivitySource(part.Plan.Record.Id))
            .ToList();

        if (!course.IsWrite)
        {
            kept.Add(backup.CourseSource);
        }

        return kept;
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

            importer ??= await _mover.GetAsync(userId);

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

        var result = await _backups.LendAsync(
            context,
            plan.Record.Id,
            storedFileName => _importer.ImportAsync(
                new ContentTransferImportRequest
                {
                    ImportId = MoodleHash.Of(context.Run.ItemId, plan.Record.Id)[..ImportIdLength],
                    ContentType = LearningConstants.ContentTypes.Course,
                    StoredFileName = storedFileName,
                    UserId = context.Run.UserId,
                    Configure = entry =>
                    {
                        entry.Put(new MoodleImportCategory { CategoryId = work.CategoryId });
                        entry.Put(new MoodleImportKept { Sources = [.. work.Kept] });
                    },
                },
                cancellationToken),
            cancellationToken);

        if (!result.IsCompleted)
        {
            plan.Parts.Clear();
            _ = result.Error is null ? plan.Fail(MoodleReasons.CourseNotFinished) : plan.Fail(MoodleReasons.Refused, result.Error);

            return;
        }

        var found = await _items.FindAsync(work.Rows.Where(row => row.ModuleId is not null).Select(row => work.Backup.ActivitySource(row.ModuleId)).Append(work.Backup.CourseSource), cancellationToken);

        if (!found.TryGetValue(LearningSourceIndexProvider.Truncate(work.Backup.CourseSource), out var courseId))
        {
            plan.Target = default;
            plan.Parts.Clear();
            plan.Fail(MoodleReasons.Refused, result.FailedRows.GetValueOrDefault(1));

            return;
        }

        plan.Target = new RecordRef(RecordKinds.ContentItem, courseId);
        plan.TargetVersion = await _items.GetCourseVersionAsync(courseId, cancellationToken);
        new MoodleCourseParts(plan, work.Backup, work.Rows).Finish(found, result.FailedRows, await _items.GetItemVersionsAsync(found.Values, cancellationToken));

        await PublishQuestionsAsync(plan, context.Run.UserId, cancellationToken);
    }

    // A quiz that people could take before asks the new questions from now on. One that nobody could take yet waits for
    // the end of the run.
    private async Task PublishQuestionsAsync(MoodleCarryPlan course, string userId, CancellationToken cancellationToken)
    {
        foreach (var part in course.Parts.Where(part => part.Kind == MoodleTables.CourseModules && part.Plan.Outcome == ImportOutcome.Updated))
        {
            if (await _surveys.FindAsync(part.Plan.Target.Id, cancellationToken) is { Version: not null } survey)
            {
                await _surveys.PublishAsync(survey, userId, withChanges: true, cancellationToken);
            }
        }
    }

    private static async Task<string> GetCategoryIdAsync(MoodleCarryContext context, MoodleRecord record, CancellationToken cancellationToken)
        => record.Get("category") is { Length: > 0 } category
            ? (await context.FindTargetsAsync(MoodleTables.CourseCategories, [category], cancellationToken)).GetValueOrDefault(category).Id
            : null;
}
