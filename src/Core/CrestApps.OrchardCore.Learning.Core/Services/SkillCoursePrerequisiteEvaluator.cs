using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Core.Services;

/// <summary>
/// Answers the <see cref="CoursePrerequisiteKinds.Skill"/> prerequisite: the learner holds the Skills skill today, in
/// the site's time zone, at any level. Skills counts the skills of every subject that names the person, such as their
/// staff profile. Registered by <see cref="LearningCoreServiceCollectionExtensions.AddLearningSkillsPrerequisites"/>
/// while the Skills feature is on.
/// </summary>
public sealed class SkillCoursePrerequisiteEvaluator : ICoursePrerequisiteEvaluator
{
    private readonly ISkillAssignmentService _skillAssignmentService;
    private readonly ILocalClock _localClock;

    /// <summary>
    /// Initializes a new instance of the <see cref="SkillCoursePrerequisiteEvaluator"/> class.
    /// </summary>
    /// <param name="skillAssignmentService">The Skills assignments.</param>
    /// <param name="localClock">The clock of the site's time zone.</param>
    public SkillCoursePrerequisiteEvaluator(ISkillAssignmentService skillAssignmentService, ILocalClock localClock)
    {
        _skillAssignmentService = skillAssignmentService;
        _localClock = localClock;
    }

    /// <inheritdoc />
    public string Kind => CoursePrerequisiteKinds.Skill;

    /// <inheritdoc />
    public async Task<bool> IsMetAsync(string userId, CoursePrerequisite prerequisite, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(prerequisite);

        if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(prerequisite.Id))
        {
            return false;
        }

        var today = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);

        return await _skillAssignmentService.HoldsAsync(SkillSubject.User(userId), prerequisite.Id, SkillProficiency.Minimum, today, cancellationToken);
    }
}
