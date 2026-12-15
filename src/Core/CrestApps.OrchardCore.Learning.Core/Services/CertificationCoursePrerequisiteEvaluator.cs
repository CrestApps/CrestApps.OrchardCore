using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Core.Services;

/// <summary>
/// Answers the <see cref="CoursePrerequisiteKinds.Certification"/> prerequisite: the learner holds a valid Skills
/// certificate of the certification today, in the site's time zone. A pending, expired or revoked certificate, or one
/// that starts later, is not enough. Registered by <see cref="LearningCoreServiceCollectionExtensions.AddLearningSkillsPrerequisites"/>
/// while the Skills feature is on.
/// </summary>
public sealed class CertificationCoursePrerequisiteEvaluator : ICoursePrerequisiteEvaluator
{
    private readonly ICertificationRecordService _certificationRecordService;
    private readonly ILocalClock _localClock;

    /// <summary>
    /// Initializes a new instance of the <see cref="CertificationCoursePrerequisiteEvaluator"/> class.
    /// </summary>
    /// <param name="certificationRecordService">The Skills certificates.</param>
    /// <param name="localClock">The clock of the site's time zone.</param>
    public CertificationCoursePrerequisiteEvaluator(ICertificationRecordService certificationRecordService, ILocalClock localClock)
    {
        _certificationRecordService = certificationRecordService;
        _localClock = localClock;
    }

    /// <inheritdoc />
    public string Kind => CoursePrerequisiteKinds.Certification;

    /// <inheritdoc />
    public async Task<bool> IsMetAsync(string userId, CoursePrerequisite prerequisite, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(prerequisite);

        if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(prerequisite.Id))
        {
            return false;
        }

        var today = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);

        return await _certificationRecordService.IsValidOnAsync(SkillSubject.User(userId), prerequisite.Id, today, cancellationToken);
    }
}
