using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Records;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Learners;

/// <summary>
/// Reads and writes the enrollments a move makes. Every kind of record of a learner goes through here, so the state, the
/// access and the percentage always come from all of them.
/// </summary>
internal sealed class MoodleLearners
{
    private readonly EnrollmentStore _enrollments;
    private readonly EnrollmentProgressStore _progress;
    private readonly ILearnerRecordImporter _importer;
    private readonly ICourseStructureService _courses;
    private readonly IContentManager _contentManager;
    private readonly IClock _clock;
    private readonly Dictionary<string, CourseOutline> _outlines = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleLearners"/> class.
    /// </summary>
    /// <param name="enrollments">The enrollments.</param>
    /// <param name="progress">The progress of the enrollments.</param>
    /// <param name="importer">Writes past learning records.</param>
    /// <param name="courses">Reads the outlines of courses.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="clock">The clock.</param>
    public MoodleLearners(
        EnrollmentStore enrollments,
        EnrollmentProgressStore progress,
        ILearnerRecordImporter importer,
        ICourseStructureService courses,
        IContentManager contentManager,
        IClock clock)
    {
        _enrollments = enrollments;
        _progress = progress;
        _importer = importer;
        _courses = courses;
        _contentManager = contentManager;
        _clock = clock;
    }

    /// <summary>
    /// Gets the current time, in UTC.
    /// </summary>
    public DateTime UtcNow => _clock.UtcNow;

    /// <summary>
    /// Loads the learners of a batch.
    /// </summary>
    /// <param name="keys">The users and their courses.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Each learner.</returns>
    public async Task<Dictionary<(string CourseId, string UserId), MoodleLearner>> LoadAsync(IEnumerable<(string CourseId, string UserId)> keys, CancellationToken cancellationToken)
    {
        var learners = new Dictionary<(string, string), MoodleLearner>();

        foreach (var course in keys.Distinct().GroupBy(key => key.CourseId, StringComparer.Ordinal))
        {
            var userIds = course.Select(key => key.UserId).ToList();
            var enrollments = (await _enrollments.ListByCourseForUsersAsync(userIds, course.Key, cancellationToken)).ToLookup(enrollment => enrollment.UserId, StringComparer.Ordinal);
            var chosen = userIds.ToDictionary(userId => userId, userId => enrollments[userId].FirstOrDefault(enrollment => enrollment.ImportedFrom == MoodleConstants.Importer) ?? enrollments[userId].FirstOrDefault(), StringComparer.Ordinal);
            var progress = (await _progress.ListByEnrollmentsAsync([.. chosen.Values.Where(enrollment => enrollment is not null).Select(enrollment => enrollment.ItemId)], cancellationToken)).ToDictionary(item => item.EnrollmentId, StringComparer.Ordinal);
            var outline = await GetOutlineAsync(course.Key, cancellationToken);

            foreach (var (userId, enrollment) in chosen)
            {
                var items = enrollment is null ? null : progress.GetValueOrDefault(enrollment.ItemId);
                var isOfThisSite = enrollment is not null && enrollment.ImportedFrom != MoodleConstants.Importer;

                learners[(course.Key, userId)] = new MoodleLearner
                {
                    CourseId = course.Key,
                    UserId = userId,
                    Enrollment = enrollment,
                    Progress = items,
                    Outline = outline,
                    IsOfThisSite = isOfThisSite,
                    IsChangedHere = enrollment is not null && !isOfThisSite && MoodleLearnerVersion.IsChanged(enrollment, items),
                };
            }
        }

        return learners;
    }

    /// <summary>
    /// Makes the enrollment and the progress of a learner who has none.
    /// </summary>
    /// <param name="learner">The learner.</param>
    public void Prepare(MoodleLearner learner)
    {
        learner.Enrollment ??= new Enrollment
        {
            UserId = learner.UserId,
            CourseId = learner.CourseId,
            ImportedFrom = MoodleConstants.Importer,
            CreatedUtc = _clock.UtcNow,
            Status = EnrollmentStatus.Withdrawn,
        };
        learner.Progress ??= new EnrollmentProgress();
    }

    /// <summary>
    /// Writes a learner.
    /// </summary>
    /// <param name="context">The run.</param>
    /// <param name="learner">The learner.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    public async Task SaveAsync(MoodleCarryContext context, MoodleLearner learner, CancellationToken cancellationToken)
    {
        var enrollment = learner.Enrollment;

        await ApplyAccessAsync(context, learner, cancellationToken);

        var dates = learner.Progress.Items.Select(item => item.FirstAccessUtc ?? item.CompletedUtc).Where(date => date is not null).ToList();

        enrollment.StartedUtc = Earliest([enrollment.StartedUtc, .. dates]);
        enrollment.LastActivityUtc = Latest([enrollment.LastActivityUtc, .. learner.Progress.Items.Select(item => item.LastAccessUtc ?? item.CompletedUtc)]);
        enrollment.CreatedUtc = Earliest([enrollment.CreatedUtc, enrollment.StartedUtc]) ?? enrollment.CreatedUtc;
        enrollment.ModifiedUtc = _clock.UtcNow;
        learner.Progress.ModifiedUtc = enrollment.LastActivityUtc ?? _clock.UtcNow;

        if (enrollment.CompletedUtc is { } completedUtc)
        {
            // What Moodle recorded as complete is complete, whatever the course asks for now.
            enrollment.Status = EnrollmentStatus.Completed;
            enrollment.ProgressPercent = 100;
            enrollment.Completion = learner.Outline is null
                ? new CompletionSnapshot { CompletedUtc = completedUtc, Grade = enrollment.Grade, Passed = enrollment.Passed }
                : CompletionSnapshotFactory.Create(learner.Outline, learner.Progress, completedUtc, enrollment.Grade, enrollment.Passed);
        }
        else
        {
            enrollment.ProgressPercent = learner.Outline is null ? 0 : CourseCompletionEvaluator.ComputePercent(learner.Outline, learner.Progress);
        }

        MoodleLearnerVersion.Mark(enrollment, learner.Progress);

        var result = await _importer.ImportAsync(new LearnerRecordImport { Enrollment = enrollment, Progress = learner.Progress }, cancellationToken);

        learner.Enrollment = result.Enrollment;
        learner.IsChangedHere = false;
    }

    // The state and the grants from all enrolments of the person in Moodle, next to those of another account of the same
    // person.
    private async Task ApplyAccessAsync(MoodleCarryContext context, MoodleLearner learner, CancellationToken cancellationToken)
    {
        var enrollment = learner.Enrollment;
        var all = await MoodleEnrolments.GetAsync(context.Source);
        var teachers = await MoodleTeachers.GetAsync(context.Source);
        var rows = learner.Accounts
            .Where(account => !teachers.IsTeacher(context.Answers, account.CourseId, account.PersonId))
            .SelectMany(account => all.Find(account.CourseId, account.PersonId))
            .ToList();
        var cohorts = await GetLinkedCohortsAsync(context, learner, rows, cancellationToken);
        var mine = rows.ToDictionary(row => ToGrant(context, learner, row, cohorts), row => row);
        var ids = mine.Keys.Select(grant => (grant.Source, grant.SourceId)).ToHashSet();
        var others = enrollment.Grants.Where(grant => !ids.Contains((grant.Source, grant.SourceId))).ToList();
        var othersHaveAccess = others.Count > 0 && enrollment.Status is EnrollmentStatus.Active or EnrollmentStatus.Expired or EnrollmentStatus.Completed;
        var begun = mine.Where(pair => pair.Value.HasBegun(_clock.UtcNow)).Select(pair => pair.Key).ToList();

        if (begun.Count > 0 || othersHaveAccess)
        {
            // An enrolment that is suspended next to one that is not gives nothing, in Moodle as here.
            enrollment.Grants = [.. othersHaveAccess ? others : [], .. begun];
            enrollment.Status = EnrollmentStatus.Active;
        }
        else
        {
            enrollment.Grants = [.. others, .. mine.Keys];
            enrollment.Status = enrollment.Grants.Count > 0 ? EnrollmentStatus.Suspended : EnrollmentStatus.Withdrawn;
        }

        enrollment.CreatedUtc = Earliest([enrollment.CreatedUtc, .. rows.Select(row => row.GivenUtc)]) ?? enrollment.CreatedUtc;
    }

    private static EnrollmentGrant ToGrant(MoodleCarryContext context, MoodleLearner learner, MoodleEnrolmentRow row, IReadOnlyDictionary<string, string> cohorts)
    {
        var grant = new EnrollmentGrant
        {
            Source = MoodleConstants.Importer,
            SourceId = $"{context.Run.SourceSystem}:{row.Id}",
            GrantedUtc = row.GivenUtc ?? context.Run.CreatedUtc,
            AccessEndsUtc = row.EndUtc,
        };

        if (row.CohortId is not null && cohorts.TryGetValue(row.CohortId, out var cohortId))
        {
            // The course has the cohort here too, so its own sync finds the enrollment and adds no second one.
            grant.Source = LearningConstants.EnrollmentSources.Cohort;
            grant.SourceId = CohortEnrollmentGrants.SourceId(cohortId, learner.CourseId, learner.UserId);
        }

        return grant;
    }

    private static async Task<IReadOnlyDictionary<string, string>> GetLinkedCohortsAsync(MoodleCarryContext context, MoodleLearner learner, IReadOnlyList<MoodleEnrolmentRow> rows, CancellationToken cancellationToken)
    {
        if (learner.Outline?.Course.TryGet<LearningCohortsPart>(out var part) != true || part.CohortIds is not { } linked || !rows.Any(row => row.CohortId is not null))
        {
            return new Dictionary<string, string>();
        }

        return (await context.FindTargetsAsync(MoodleTables.Cohorts, rows.Select(row => row.CohortId), cancellationToken))
            .Where(pair => linked.Contains(pair.Value.Id))
            .ToDictionary(pair => pair.Key, pair => pair.Value.Id, StringComparer.Ordinal);
    }

    private async Task<CourseOutline> GetOutlineAsync(string courseId, CancellationToken cancellationToken)
    {
        if (!_outlines.TryGetValue(courseId, out var outline))
        {
            var course = await _contentManager.GetAsync(courseId, VersionOptions.Latest);

            _outlines[courseId] = outline = course is null ? null : await _courses.GetLatestOutlineAsync(course, cancellationToken);
        }

        return outline;
    }

    private static DateTime? Earliest(IEnumerable<DateTime?> dates)
        => dates.Where(date => date is not null).Min();

    private static DateTime? Latest(IEnumerable<DateTime?> dates)
        => dates.Where(date => date is not null).Max();
}
