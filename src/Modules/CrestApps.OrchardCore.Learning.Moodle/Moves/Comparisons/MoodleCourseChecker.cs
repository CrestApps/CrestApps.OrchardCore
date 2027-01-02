using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Records;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Comparisons;

/// <summary>
/// Compares the courses, and with each its activities and files.
/// </summary>
internal sealed class MoodleCourseChecker : MoodleRecordChecker
{
    private const int ShownHashLength = 12;

    private readonly MoodleStoredFiles _files;
    private readonly IContentManager _contentManager;

    public MoodleCourseChecker(
        MoodleStoredFiles files,
        IContentManager contentManager,
        IClock clock,
        ILocalClock localClock)
        : base(clock, localClock)
    {
        _files = files;
        _contentManager = contentManager;
    }

    public override string Kind => MoodleTables.Courses;

    public override int Order => MoodleStageOrder.Courses;

    public override int BatchSize => 1; // A course can have thousands of files.

    protected override async Task CompareAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecordCheck> checks, CancellationToken cancellationToken)
    {
        foreach (var check in checks)
        {
            var read = await context.Source.ReadCourseAsync(check.Record.Id, cancellationToken);

            if (read?.Backup is not { } backup)
            {
                check.Plan.Fail(MoodleReasons.SourceUnreadable, read?.Error ?? MoodleBackupErrors.NoBackupFile);

                continue;
            }

            var course = await _contentManager.GetAsync(check.Target.Id, VersionOptions.Latest);

            if (course is null)
            {
                check.Miss();
            }
            else
            {
                check.Comparison.Text(MoodleComparedFields.Title, check.Record.Get("fullname"), course.DisplayText);
                check.Settle();
            }

            await CompareFilesAsync(check.Plan, backup, course, null, MoodleCourseFiles.OfCourse(backup), cancellationToken);
            await CompareActivitiesAsync(context, check.Plan, backup, cancellationToken);
            LeaveOut(check.Plan, backup);
        }
    }

    private async Task CompareActivitiesAsync(MoodleCarryContext context, MoodleCarryPlan course, MoodleBackup backup, CancellationToken cancellationToken)
    {
        var entries = await context.FindAsync(MoodleTables.CourseModules, backup.Activities.Select(activity => activity.ModuleId), cancellationToken);
        var items = (await _contentManager.GetAsync(entries.Values.Select(entry => entry.Target.Id).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal), VersionOptions.Latest)).ToDictionary(item => item.ContentItemId, StringComparer.Ordinal);

        foreach (var activity in backup.Activities)
        {
            var plan = Add(course, MoodleTables.CourseModules, activity.ModuleId, activity.Name);
            var item = CanCompare(plan, entries.GetValueOrDefault(activity.ModuleId)) ? items.GetValueOrDefault(plan.Target.Id) : null;

            if (item is not null)
            {
                plan.Settle(ImportOutcome.Unchanged, MoodleComparisonReasons.Same);
            }
            else if (plan.Outcome != ImportOutcome.NotCarried)
            {
                plan.Settle(ImportOutcome.Conflict, plan.Reason?.Code ?? MoodleComparisonReasons.Missing);
            }

            await CompareFilesAsync(course, backup, item, activity, MoodleCourseFiles.OfActivity(backup, activity, isMoved: plan.Outcome != ImportOutcome.NotCarried), cancellationToken);
        }
    }

    private async Task CompareFilesAsync(MoodleCarryPlan course, MoodleBackup backup, ContentItem item, MoodleActivity activity, IReadOnlyList<MoodleExpectedFile> files, CancellationToken cancellationToken)
    {
        if (files.Count == 0)
        {
            return;
        }

        var hashes = item is null ? [] : await _files.HashMediaAsync(item, files.Select(file => file.File.FileSize).ToHashSet(), cancellationToken);

        if (item is not null && files.Any(file => file.IsPackage))
        {
            var packed = await _files.HashPackageAsync(item, cancellationToken);

            hashes.UnionWith(packed);

            if (!MoodleCourseFiles.IsExtractedPackage(backup, activity))
            {
                await AddPackagesAsync(hashes, packed, backup, files, cancellationToken);
            }
        }

        foreach (var file in files)
        {
            var plan = Add(course, MoodleTables.Files, file.File.Id, file.File.FileName);

            plan.Target = item is null ? default : new RecordRef(RecordKinds.ContentItem, item.ContentItemId);

            if (hashes.Contains(file.File.ContentHash))
            {
                var hash = file.File.ContentHash[..Math.Min(ShownHashLength, file.File.ContentHash.Length)];

                plan.Settle(ImportOutcome.Unchanged, MoodleComparisonReasons.Same, MoodleComparedFields.File, hash, hash);
            }
            else if (file.IsExpected)
            {
                plan.Settle(ImportOutcome.Conflict, MoodleComparisonReasons.Missing);
            }
            else
            {
                // The name of a file somebody handed in may be theirs.
                plan.PersonId = file.File.UserId;
                plan.Skip(MoodleComparisonReasons.FileNotMoved);
            }
        }
    }

    // A package is the one of Moodle when everything in it is in that one too. What a package never needs is not kept.
    private static async Task AddPackagesAsync(HashSet<string> hashes, HashSet<string> packed, MoodleBackup backup, IReadOnlyList<MoodleExpectedFile> files, CancellationToken cancellationToken)
    {
        foreach (var file in files.Where(file => file.IsPackage))
        {
            if (packed.Count == 0 || backup.GetContentPath(file.File) is not { } path)
            {
                continue;
            }

            await using var content = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);

            if (packed.IsSubsetOf(await MoodleStoredFiles.HashArchiveAsync(content, cancellationToken)))
            {
                hashes.Add(file.File.ContentHash);
            }
        }
    }

    // The files nothing of the course names, such as what people handed in or wrote.
    private static void LeaveOut(MoodleCarryPlan course, MoodleBackup backup)
    {
        var seen = course.Parts.Where(part => part.Kind == MoodleTables.Files).Select(part => part.Plan.Record.Id).ToHashSet(StringComparer.Ordinal);

        foreach (var file in backup.Files.Values.Where(file => MoodleCourseFiles.IsCounted(file) && !seen.Contains(file.Id)))
        {
            var plan = Add(course, MoodleTables.Files, file.Id, file.FileName);

            plan.PersonId = file.UserId;
            plan.Skip(MoodleComparisonReasons.FileNotMoved);
        }
    }

    private static MoodleCarryPlan Add(MoodleCarryPlan course, string kind, string id, string label)
    {
        var plan = new MoodleCarryPlan(new MoodleRecord(kind, id, new Dictionary<string, string>())) { Label = label, GroupId = course.Record.Id };

        course.Parts.Add(new MoodleCarryPart(kind, plan));

        return plan;
    }
}
