using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Core.Handlers;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Learning.Handlers;

/// <summary>
/// Keeps the staff and the enrollment mode of a course as they are stored when a signed-in person who may not change
/// them saves the course, whatever saves it: the editor, the content API, an import, a restore or any other code. The
/// values decide who gets in and who reads learner records, so <see cref="CourseSettingsPolicy"/> applies on every save,
/// not only in the editor.
/// </summary>
internal sealed class CourseSettingsGuardHandler : ProtectedPartHandlerBase<CoursePart, CourseSettingsGuardHandler.StoredSettings>
{
    // The policy reads the course through the content manager, which needs this handler.
    private readonly Lazy<CourseSettingsPolicy> _policy;

    public CourseSettingsGuardHandler(
        ISession session,
        IHttpContextAccessor httpContextAccessor,
        IEnumerable<IUserAccessor> userAccessors,
        Lazy<CourseSettingsPolicy> policy,
        ILogger<CourseSettingsGuardHandler> logger,
        IStringLocalizer<CourseSettingsGuardHandler> stringLocalizer)
        : base(session, httpContextAccessor, userAccessors, logger, stringLocalizer)
    {
        _policy = policy;
    }

    /// <inheritdoc />
    public override Task CreatingAsync(CreateContentContext context)
        => GuardAsync(context.ContentItem);

    /// <inheritdoc />
    public override Task UpdatingAsync(UpdateContentContext context)
        => GuardAsync(context.ContentItem);

    /// <inheritdoc />
    public override Task ImportingAsync(ImportContentContext context)
        => GuardAsync(context.ContentItem);

    /// <inheritdoc />
    protected override StoredSettings GetValue(CoursePart part)
        => new(JsonSerializer.Serialize(part.Staff ?? []), part.EnrollmentMode);

    /// <inheritdoc />
    protected override Task ValidateAsync(ValidateContentContext context, ClaimsPrincipal user)
        // Once more: the content manager only logs an exception of the handlers above, and here one fails the save.
        => GuardAsync(context.ContentItem);

    private async Task GuardAsync(ContentItem contentItem)
    {
        if (GetSignedInUser() is not { } user ||
            !contentItem.TryGet<CoursePart>(out var part) ||
            await _policy.Value.CanChangeEnrollmentSettingsAsync(user, contentItem.ContentItemId))
        {
            return;
        }

        // A course that was never stored keeps no staff and the default mode until someone who may sets them.
        var stored = await GetStoredValueAsync(contentItem);

        part.Staff = stored is null ? [] : JsonSerializer.Deserialize<List<CourseStaffMember>>(stored.StaffJson);
        part.EnrollmentMode = stored?.EnrollmentMode ?? default;
        part.Apply();
    }

    internal sealed record StoredSettings(string StaffJson, EnrollmentMode EnrollmentMode);
}
