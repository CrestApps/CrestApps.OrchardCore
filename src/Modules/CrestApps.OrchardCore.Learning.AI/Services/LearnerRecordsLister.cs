using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Users;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.AI.Services;

/// <summary>
/// The kinds of learner lists the staff tools return.
/// </summary>
public enum LearnerRecordsListKind
{
    /// <summary>
    /// Active enrollments whose due date has passed.
    /// </summary>
    Overdue,

    /// <summary>
    /// Active enrollments whose access ends within a window.
    /// </summary>
    ExpiringSoon,
}

/// <summary>
/// One learner of a staff list: status and dates only, never answers or grades.
/// </summary>
public sealed class LearnerRecordsRow
{
    /// <summary>
    /// Gets or sets the learner's name.
    /// </summary>
    public string Learner { get; set; }

    /// <summary>
    /// Gets or sets the course title.
    /// </summary>
    public string Course { get; set; }

    /// <summary>
    /// Gets or sets the enrollment number.
    /// </summary>
    public string Enrollment { get; set; }

    /// <summary>
    /// Gets or sets the local due date and time.
    /// </summary>
    public string Due { get; set; }

    /// <summary>
    /// Gets or sets the local time access ends.
    /// </summary>
    public string AccessEnds { get; set; }

    /// <summary>
    /// Gets or sets the share of required items completed.
    /// </summary>
    public int ProgressPercent { get; set; }
}

/// <summary>
/// A staff list of learners.
/// </summary>
public sealed class LearnerRecordsList
{
    /// <summary>
    /// Gets or sets the rows.
    /// </summary>
    public IList<LearnerRecordsRow> Rows { get; set; } = [];

    /// <summary>
    /// Gets or sets whether more rows may exist than were looked at.
    /// </summary>
    public bool MayHaveMore { get; set; }

    /// <summary>
    /// Gets or sets the time zone the times are in.
    /// </summary>
    public string TimeZone { get; set; }
}

/// <summary>
/// Lists overdue learners and learners whose access ends soon, across every course.
/// </summary>
internal sealed class LearnerRecordsLister
{
    private readonly ICourseStructureService _courseStructure;
    private readonly IEnrollmentStore _enrollments;
    private readonly IUserSearchService _users;
    private readonly IClock _clock;
    private readonly ILocalClock _localClock;

    /// <summary>
    /// Initializes a new instance of the <see cref="LearnerRecordsLister"/> class.
    /// </summary>
    public LearnerRecordsLister(
        ICourseStructureService courseStructure,
        IEnrollmentStore enrollments,
        IUserSearchService users,
        IClock clock,
        ILocalClock localClock)
    {
        _courseStructure = courseStructure;
        _enrollments = enrollments;
        _users = users;
        _clock = clock;
        _localClock = localClock;
    }

    /// <summary>
    /// Lists learners.
    /// </summary>
    /// <param name="kind">The list.</param>
    /// <param name="days">For learners whose access ends soon, the window in days.</param>
    /// <param name="take">The most rows to return.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The list.</returns>
    public async Task<LearnerRecordsList> ListAsync(LearnerRecordsListKind kind, int days, int take, CancellationToken cancellationToken)
    {
        take = Math.Clamp(take, 1, 50);

        var (count, items) = await _enrollments.PageAsync(CreateQuery(kind, days), 1, take, cancellationToken);
        var rows = items.Where(enrollment => enrollment.UserId is not null).ToList();

        return new LearnerRecordsList
        {
            Rows = await DescribeAsync(rows),
            MayHaveMore = count > items.Count,
            TimeZone = await LearningAIDates.TimeZoneAsync(_localClock),
        };
    }

    private EnrollmentQuery CreateQuery(LearnerRecordsListKind kind, int days)
    {
        var now = _clock.UtcNow;

        return kind == LearnerRecordsListKind.Overdue
            ? new EnrollmentQuery
            {
                Status = EnrollmentStatus.Active,
                DueBeforeUtc = now,
                Order = EnrollmentOrder.DueSoonest,
            }
            : new EnrollmentQuery
            {
                Status = EnrollmentStatus.Active,
                AccessEndsAfterUtc = now,
                AccessEndsBeforeUtc = now.AddDays(Math.Clamp(days, 1, 90)),
                Order = EnrollmentOrder.AccessEndsSoonest,
            };
    }

    private async Task<IList<LearnerRecordsRow>> DescribeAsync(IReadOnlyList<Enrollment> enrollments)
    {
        var names = (await _users.GetAsync(enrollments.Select(enrollment => enrollment.UserId).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal)))
            .ToDictionary(found => found.UserId, found => string.IsNullOrWhiteSpace(found.DisplayName) ? found.UserName : found.DisplayName, StringComparer.Ordinal);
        var courses = new Dictionary<string, string>(StringComparer.Ordinal);
        var rows = new List<LearnerRecordsRow>();

        foreach (var enrollment in enrollments)
        {
            if (!courses.TryGetValue(enrollment.CourseId ?? string.Empty, out var title))
            {
                title = (await _courseStructure.GetCourseAsync(enrollment.CourseId))?.DisplayText ?? enrollment.CourseId;
                courses[enrollment.CourseId ?? string.Empty] = title;
            }

            rows.Add(new LearnerRecordsRow
            {
                Learner = names.TryGetValue(enrollment.UserId ?? string.Empty, out var name) ? name : enrollment.UserId,
                Course = title,
                Enrollment = enrollment.Number,
                Due = await LearningAIDates.FormatAsync(_localClock, enrollment.DueUtc),
                AccessEnds = await LearningAIDates.FormatAsync(_localClock, enrollment.AccessEndsUtc),
                ProgressPercent = enrollment.ProgressPercent,
            });
        }

        return rows;
    }
}
