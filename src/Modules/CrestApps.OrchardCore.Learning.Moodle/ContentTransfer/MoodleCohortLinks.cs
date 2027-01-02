using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Learning.Moodle.ContentTransfer;

/// <summary>
/// Tells why a course cannot be linked to the cohort it is synchronized with in Moodle.
/// </summary>
internal sealed class MoodleCohortLinks
{
    private const int MaximumCohorts = 10_000;

    private readonly ICohortService _cohorts;
    private readonly bool _canLink;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleCohortLinks"/> class.
    /// </summary>
    /// <param name="cohorts">The cohorts, or none when they are turned off.</param>
    /// <param name="targets">What links courses to cohorts, or none when that is turned off.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public MoodleCohortLinks(IEnumerable<ICohortService> cohorts, IEnumerable<ICohortLearningTarget> targets, IAuthorizationService authorizationService, IStringLocalizer<MoodleSourceRowFilter> stringLocalizer)
    {
        _cohorts = cohorts.FirstOrDefault();
        _canLink = _cohorts is not null && targets.Any();
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    /// <summary>
    /// Finds what keeps a course from being linked to a cohort.
    /// </summary>
    /// <param name="backup">The course.</param>
    /// <param name="cohortSync">The cohort sync in Moodle.</param>
    /// <param name="importer">The person who imports it, or <see langword="null"/> when they are not known.</param>
    /// <returns>The problem, or <see langword="null"/> when the course is linked.</returns>
    public async Task<LocalizedString> FindProblemAsync(MoodleBackup backup, MoodleEnrolment cohortSync, ClaimsPrincipal importer)
    {
        var title = string.IsNullOrWhiteSpace(backup.Course.FullName) ? backup.Course.ShortName : backup.Course.FullName;
        var name = MoodleCourseRows.CohortName(cohortSync, S);

        if (!_canLink)
        {
            return S["{0}: Moodle enrols learners by the cohort \"{1}\"; turn on 'Cohorts' and 'Enrollment by cohort' and import the backup again.", title, name];
        }

        // One message whether the cohort exists or the importer may not link it: the report never tells which cohorts the
        // site has to someone who may not manage enrollments.
        return importer is null ||
            !await _authorizationService.AuthorizeAsync(importer, LearningPermissions.ManageEnrollments) ||
            MoodleCohorts.Match(cohortSync, (await _cohorts.ListAsync(MaximumCohorts)).Select(cohort => (cohort.CohortId, cohort.Name))) is null
                ? S["{0}: Moodle enrols learners by the cohort \"{1}\"; it is not linked to the course. A cohort is linked only when the site has a cohort of the same ID number or name ('Content' > 'Cohorts') and the person importing may manage enrollments; then import the backup again.", title, name]
                : null;
    }
}
