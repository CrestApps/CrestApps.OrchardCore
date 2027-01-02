using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Core.Indexes;
using CrestApps.OrchardCore.Learning.Moodle.ContentTransfer;
using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Addresses;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Courses;

/// <summary>
/// Writes down what becomes of every activity of a course, and everything the importer has to say, in the order of the
/// backup.
/// </summary>
internal sealed class MoodleCourseParts
{
    private readonly MoodleCarryPlan _course;
    private readonly MoodleBackup _backup;
    private readonly IReadOnlyList<MoodleCourseRow> _rows;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleCourseParts"/> class.
    /// </summary>
    /// <param name="course">The course, whose own outcome is settled.</param>
    /// <param name="backup">The backup.</param>
    /// <param name="rows">What the import makes of it.</param>
    public MoodleCourseParts(MoodleCarryPlan course, MoodleBackup backup, IReadOnlyList<MoodleCourseRow> rows)
    {
        _course = course;
        _backup = backup;
        _rows = rows;
    }

    /// <summary>
    /// Plans every activity before the import.
    /// </summary>
    /// <param name="found">The items that are here, by where they come from.</param>
    /// <param name="entries">What earlier runs made of the activities, or <see langword="null"/> when none imported the course.</param>
    /// <param name="versions">The version of each item those runs made that is still here.</param>
    public void Plan(IReadOnlyDictionary<string, string> found, IReadOnlyDictionary<string, ImportLedgerEntry> entries, IReadOnlyDictionary<string, string> versions)
        => Add(new Dictionary<int, string>(), (row, activity, message) =>
        {
            var entry = entries?.GetValueOrDefault(row.ModuleId);
            var target = Find(found, row);

            if (_backup.FindActivity(row.ModuleId) is { } source)
            {
                activity.SourceHash = MoodleContentHash.OfActivity(_backup, source);
            }

            if (message is not null)
            {
                return activity.Fail(MoodleReasons.NotImported, message);
            }

            if (_course.Reason?.Code == MoodleReasons.DeletedHere)
            {
                activity.Target = entry?.Target ?? default;

                return activity.Settle(ImportOutcome.Conflict, MoodleReasons.DeletedHere);
            }

            if (entry is { Target.IsEmpty: false })
            {
                var version = versions.GetValueOrDefault(entry.Target.Id);

                activity.TargetVersion = version;

                if (version is null || entry.TargetVersion is not null)
                {
                    return activity.Compare(entry, version);
                }

                // Somebody imported it by hand before the move, and may have worked on it since.
                activity.Target = entry.Target;

                return activity.Settle(ImportOutcome.Unchanged);
            }

            if (target is not null)
            {
                activity.Target = new RecordRef(RecordKinds.ContentItem, target);

                return activity.Settle(entries is null ? _course.Outcome : ImportOutcome.Matched);
            }

            return entries is not null || _course.Outcome == ImportOutcome.Created
                ? activity.Settle(ImportOutcome.Created)
                : activity.Fail(MoodleReasons.NotImported, message);
        });

    /// <summary>
    /// Tells what the import made of every activity that was planned to be written.
    /// </summary>
    /// <param name="found">The items that are here now, by where they come from.</param>
    /// <param name="failed">Why rows failed, by their number in the import.</param>
    /// <param name="versions">The version of each item.</param>
    public void Finish(IReadOnlyDictionary<string, string> found, IReadOnlyDictionary<int, string> failed, IReadOnlyDictionary<string, string> versions)
    {
        var planned = _course.Parts
            .Where(part => part.Kind == MoodleTables.CourseModules)
            .ToDictionary(part => part.Plan.Record.Id, part => part.Plan, StringComparer.Ordinal);

        Add(failed, (row, activity, message) =>
        {
            if (planned.GetValueOrDefault(row.ModuleId) is { IsWrite: false } kept)
            {
                return kept;
            }

            if (message is not null || Find(found, row) is not { } itemId)
            {
                return activity.Fail(MoodleReasons.NotImported, message);
            }

            activity.Target = new RecordRef(RecordKinds.ContentItem, itemId);
            activity.TargetVersion = versions.GetValueOrDefault(itemId);
            activity.SourceHash = planned.GetValueOrDefault(row.ModuleId)?.SourceHash;

            return activity.Settle(planned.GetValueOrDefault(row.ModuleId)?.Outcome ?? ImportOutcome.Created);
        });
    }

    private void Add(IReadOnlyDictionary<int, string> failed, Func<MoodleCourseRow, MoodleCarryPlan, string, MoodleCarryPlan> settle)
    {
        var notes = 0;
        _course.Parts.Clear();

        foreach (var (index, row) in _rows.Index().Skip(1))
        {
            var message = row.Message ?? failed.GetValueOrDefault(index + 1);

            if (row.ModuleId is null)
            {
                // What is hidden in Moodle stays a draft here, which the last stage says.
                if (message is not null && row.Kind != MoodleCourseRowKind.Hidden)
                {
                    notes++;
                    Add(MoodleLedgerKinds.CourseNotes, Create(MoodleLedgerKinds.CourseNotes, $"{_course.Record.Id}:{notes}", null)
                        .Skip(row.Kind == MoodleCourseRowKind.NeedsAttention ? MoodleReasons.NeedsAttention : MoodleReasons.NotImported, message));
                }

                continue;
            }

            var activity = Create(MoodleTables.CourseModules, row.ModuleId, _backup.FindActivity(row.ModuleId)?.Name);

            Add(MoodleTables.CourseModules, row.Kind == MoodleCourseRowKind.SkippedActivity
                ? activity.Skip(MoodleReasons.NotImported, message)
                : settle(row, activity, message));
        }

        foreach (var activity in _backup.Activities.Where(activity => MoodleCourseRows.IsPartOfCourse(activity.ModuleName)))
        {
            var part = Create(MoodleTables.CourseModules, activity.ModuleId, activity.Name);

            part.Target = _course.Target;
            Add(MoodleTables.CourseModules, part.Settle(ImportOutcome.Matched, MoodleReasons.PartOfCourse));
        }
    }

    private void Add(string kind, MoodleCarryPlan plan)
        => _course.Parts.Add(new MoodleCarryPart(kind, plan));

    private MoodleCarryPlan Create(string kind, string id, string label)
        => new(new MoodleRecord(kind, id, new Dictionary<string, string>()))
        {
            Label = label,
            GroupId = _course.GroupId,
            Aliases = kind == MoodleTables.CourseModules ? MoodleAddressNames.OfActivity(_backup.FindActivity(id)) : null,
        };

    private string Find(IReadOnlyDictionary<string, string> found, MoodleCourseRow row)
        => found.GetValueOrDefault(LearningSourceIndexProvider.Truncate(_backup.ActivitySource(row.ModuleId)));
}
