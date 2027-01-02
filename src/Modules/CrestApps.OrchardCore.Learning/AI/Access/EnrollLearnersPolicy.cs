using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Learning.AI.Access;

/// <summary>
/// Lets someone enroll people in the course a call names, as its page does: with the permission to manage enrollments, or
/// as an instructor or assistant of the course.
/// </summary>
internal sealed class EnrollLearnersPolicy : AIToolPermissionPolicy
{
    private readonly EnrollmentListService _enrollments;
    private readonly LearningAIRecords _records;

    /// <summary>
    /// Initializes a new instance of the <see cref="EnrollLearnersPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="enrollments">Answers which courses a user may enroll people in.</param>
    /// <param name="records">Finds the course a call names.</param>
    public EnrollLearnersPolicy(
        IAuthorizationService authorizationService,
        EnrollmentListService enrollments,
        LearningAIRecords records)
        : base(authorizationService)
    {
        _enrollments = enrollments;
        _records = records;
    }

    /// <inheritdoc/>
    public override Permission Permission => LearningPermissions.ManageEnrollments;

    /// <inheritdoc/>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
        => await _enrollments.GetEnrollableCourseIdsAsync(user) is not { Count: 0 };

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        // Nothing is left out for someone who may enroll in every course; the tool says so when the course isn't there.
        if (await _enrollments.GetEnrollableCourseIdsAsync(context.User) is not { } courseIds)
        {
            return AIToolAccessDecision.Allow();
        }

        if (courseIds.Count == 0)
        {
            return AIToolAccessDecision.Refuse();
        }

        if (AIModuleTools.ReadString(context.Arguments, "team") is not null)
        {
            return AIToolAccessDecision.Refuse("Only someone who may manage all enrollments can enroll a whole team. Name the people instead.");
        }

        var reference = AIModuleTools.ReadString(context.Arguments, "course");
        var (course, problem) = reference is null
            ? (null, "give the course.")
            : await _records.FindCourseAsync(reference, courseIds, cancellationToken);

        return course is not null && await AuthorizationService.AuthorizeAsync(context.User, Permission, new LearningCourseResource(course.ContentItemId))
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse($"Among the courses the current user teaches or assists on: {problem ?? "they may not enroll people in this one."}");
    }
}
