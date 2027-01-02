using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Courses;
using CrestApps.OrchardCore.Records;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Roles;

/// <summary>
/// Puts people on the staff of courses.
/// </summary>
internal sealed class MoodleCourseStaff
{
    private readonly IContentManager _contentManager;
    private readonly MoodleCourseWriter _courses;
    private readonly Dictionary<string, HashSet<(string UserId, string Role)>> _staff = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleCourseStaff"/> class.
    /// </summary>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="courses">Changes courses.</param>
    public MoodleCourseStaff(IContentManager contentManager, MoodleCourseWriter courses)
    {
        _contentManager = contentManager;
        _courses = courses;
    }

    /// <summary>
    /// Plans to put a person on the staff of a course.
    /// </summary>
    /// <param name="plan">The plan to settle.</param>
    /// <param name="entry">What an earlier run wrote down, or <see langword="null"/>.</param>
    /// <param name="moodleCourseId">The course in Moodle.</param>
    /// <param name="course">The course, empty when it is still to be made.</param>
    /// <param name="user">The user, empty when it is still to be made.</param>
    /// <param name="role">The role in the course.</param>
    public async Task PlanAsync(MoodleCarryPlan plan, ImportLedgerEntry entry, string moodleCourseId, RecordRef course, RecordRef user, string role)
    {
        plan.GroupId = moodleCourseId;

        if (course.IsEmpty || user.IsEmpty)
        {
            plan.Settle(ImportOutcome.Created);

            return;
        }

        if (!_staff.TryGetValue(course.Id, out var staff))
        {
            var item = await _contentManager.GetAsync(course.Id, VersionOptions.Latest);

            _staff[course.Id] = staff = [.. (item?.TryGet<CoursePart>(out var part) == true ? part.Staff ?? [] : []).Select(member => (member.UserId, member.Role))];
        }

        var isStaff = staff.Contains((user.Id, role));

        plan.Target = new RecordRef(MoodleTargetKinds.CourseStaff, user.Id);
        plan.SourceHash = MoodleHash.Of(course.Id, user.Id, role);

        if (entry is { Target.IsEmpty: false } && entry.SourceHash == plan.SourceHash)
        {
            // Somebody took the person off the staff here, and they stay off.
            plan.TargetVersion = entry.TargetVersion;
            plan.Settle(isStaff ? ImportOutcome.Unchanged : ImportOutcome.Conflict, isStaff ? null : MoodleReasons.DeletedHere);

            return;
        }

        var before = entry?.TargetVersion;

        // Two roles of Moodle, or one on a category and one on the course, may come to the same.
        if (isStaff && before is null)
        {
            plan.Settle(ImportOutcome.Matched);

            return;
        }

        staff.Add((user.Id, role));
        plan.State = new MoodleStaffChange(moodleCourseId, course.Id, user.Id, role, before);
        plan.TargetVersion = role;
        plan.Settle(before is null ? ImportOutcome.Created : ImportOutcome.Updated);
    }

    /// <summary>
    /// Puts the people that were planned on the staff.
    /// </summary>
    /// <param name="context">The run.</param>
    /// <param name="plans">The plans.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    public async Task CarryAsync(MoodleCarryContext context, IEnumerable<MoodleCarryPlan> plans, CancellationToken cancellationToken)
    {
        foreach (var course in plans.Where(plan => plan.IsWrite && plan.State is MoodleStaffChange).GroupBy(plan => ((MoodleStaffChange)plan.State).CourseId, StringComparer.Ordinal))
        {
            var changes = course.Select(plan => (MoodleStaffChange)plan.State).ToList();

            if (!await _courses.ChangeAsync(context, changes[0].MoodleCourseId, course.Key, item => Apply(item, changes), cancellationToken))
            {
                foreach (var plan in course)
                {
                    plan.Skip(MoodleReasons.DeletedHere);
                }
            }
        }
    }

    private static void Apply(ContentItem course, IReadOnlyList<MoodleStaffChange> changes)
        => course.Alter<CoursePart>(part =>
        {
            var staff = (part.Staff ?? []).ToList();

            foreach (var change in changes)
            {
                staff.RemoveAll(member => member.UserId == change.UserId && (member.Role == change.Role || (change.Before is not null && member.Role == change.Before)));
                staff.Add(new CourseStaffMember { UserId = change.UserId, Role = change.Role });
            }

            part.Staff = staff;
        });
}
