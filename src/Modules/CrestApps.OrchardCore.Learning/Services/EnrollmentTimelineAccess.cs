using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Core.Surveys;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.Learning.Services;

/// <summary>
/// Says who may read an enrollment's timeline and follow-ups: those who may open the enrollment in the admin. Nobody
/// writes on it by hand.
/// </summary>
internal sealed class EnrollmentTimelineAccess : ITimelineAccessProvider
{
    private readonly IAuthorizationService _authorizationService;
    private readonly IEnrollmentStore _enrollments;

    public EnrollmentTimelineAccess(IAuthorizationService authorizationService, IEnrollmentStore enrollments)
    {
        _authorizationService = authorizationService;
        _enrollments = enrollments;
    }

    public string SubjectKind => LearningSurveyContexts.EnrollmentKind;

    // A learner may see their own enrollment, not what the staff plans to ask about it.
    public async Task<bool> CanViewAsync(ClaimsPrincipal user, RecordRef subject, TimelineVisibility visibility, CancellationToken cancellationToken = default)
        => !string.IsNullOrEmpty(subject.Id)
            && await _enrollments.FindByIdAsync(subject.Id, cancellationToken) is { } enrollment
            && enrollment.UserId != user?.FindFirstValue(ClaimTypes.NameIdentifier)
            && await _authorizationService.AuthorizeAsync(user, LearningPermissions.ViewLearnerRecords, enrollment);

    public Task<bool> CanAddAsync(ClaimsPrincipal user, RecordRef subject, string kind, TimelineVisibility visibility, CancellationToken cancellationToken = default)
        => Task.FromResult(false);
}
