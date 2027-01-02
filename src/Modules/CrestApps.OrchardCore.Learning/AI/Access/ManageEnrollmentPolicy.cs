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
/// Checks that someone may manage the enrollment a call names, as its page does: with the permission to manage
/// enrollments, or as an instructor or assistant of its course.
/// </summary>
internal sealed class ManageEnrollmentPolicy : AIToolRecordPolicy<Enrollment>
{
    private readonly EnrollmentListService _enrollments;
    private readonly LearningAIRecords _records;

    /// <summary>
    /// Initializes a new instance of the <see cref="ManageEnrollmentPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="enrollments">Answers which courses a user may manage the enrollments of.</param>
    /// <param name="records">Finds the enrollment a call names.</param>
    public ManageEnrollmentPolicy(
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
    protected override async ValueTask<Enrollment> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
        => await _records.FindEnrollmentAsync(AIModuleTools.ReadString(context.Arguments, "enrollment"), cancellationToken);

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
        => AIModuleTools.ReadString(context.Arguments, "enrollment") is { } reference
            ? $"The current user may manage no enrollment with the number or id '{reference}'. Find it with listEnrollments."
            : "The enrollment argument is required: give the number or id listEnrollments returns.";
}
