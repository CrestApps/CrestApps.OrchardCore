using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.Calendars.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Calendars.AI.Access;

/// <summary>
/// Checks who may create or change a calendar, as the calendar editor does: whoever uses calendars, and choosing whose
/// personal calendar it is needs the permission to manage all calendars. The calendar service then decides which calendars the
/// caller may create or change.
/// </summary>
internal sealed class SaveCalendarPolicy : AIToolPermissionPolicy
{
    private readonly ICalendarTypeManager _typeManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="SaveCalendarPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="typeManager">The calendar types.</param>
    public SaveCalendarPolicy(
        IAuthorizationService authorizationService,
        ICalendarTypeManager typeManager)
        : base(authorizationService)
    {
        _typeManager = typeManager;
    }

    /// <inheritdoc/>
    public override Permission Permission => CalendarPermissions.AccessCalendars;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return AIToolAccessDecision.Refuse();
        }

        return !await ChoosesPersonalOwnerAsync(context, cancellationToken) || await AuthorizationService.AuthorizeAsync(context.User, CalendarPermissions.ManageAllCalendars)
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse("Nothing was saved: choosing whose personal calendar it is needs the permission to manage all calendars. Leave ownerId out.");
    }

    private async Task<bool> ChoosesPersonalOwnerAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        var ownerId = CalendarToolSupport.ReadRaw(context.Arguments, "ownerId");

        if (string.IsNullOrEmpty(ownerId))
        {
            return false;
        }

        var calendarId = CalendarToolSupport.ReadRaw(context.Arguments, "calendarId");

        if (string.IsNullOrEmpty(calendarId))
        {
            // A new personal calendar is the caller's own unless the call says otherwise.
            var type = CalendarToolSupport.ReadRaw(context.Arguments, "type");

            return !string.IsNullOrEmpty(type) &&
                _typeManager.FindType(type)?.OwnerKind == CalendarOwnerKind.User &&
                !string.Equals(ownerId, CalendarUser.GetId(context.User), StringComparison.Ordinal);
        }

        // The tool answers the same for a calendar the caller can't see and one that does not exist.
        var (calendar, _) = await CalendarToolSupport.FindCalendarAsync(context.Services, context.User, calendarId, cancellationToken);

        return calendar?.OwnerKind == CalendarOwnerKind.User && !string.Equals(ownerId, calendar.OwnerId, StringComparison.Ordinal);
    }
}
