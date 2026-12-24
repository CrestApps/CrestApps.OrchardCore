using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Calendars.Models;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Calendars.AI.Access;

/// <summary>
/// Checks who may read an event a call names, as the calendar does before it shows the details: the people of the event, and
/// whoever may read its calendar. A private event needs the right to change the calendar.
/// </summary>
internal sealed class ViewCalendarEventPolicy : AIToolRecordPolicy<CalendarEvent>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ViewCalendarEventPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public ViewCalendarEventPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => CalendarPermissions.ViewCalendarEvents;

    /// <summary>
    /// Determines whether a user may pick the tool. Whoever uses calendars has events of their own to read.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return AuthorizationService.AuthorizeAsync(user, CalendarPermissions.AccessCalendars);
    }

    /// <inheritdoc/>
    protected override async ValueTask<CalendarEvent> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        var (calendarEvent, _) = await GetCalendarEventTool.LoadAsync(context.Services, CalendarToolSupport.ReadRaw(context.Arguments, "eventId"), cancellationToken);

        return calendarEvent;
    }

    /// <inheritdoc/>
    protected override async Task<bool> IsAuthorizedAsync(AIToolAccessContext context, CalendarEvent record)
    {
        return await AuthorizationService.AuthorizeAsync(context.User, CalendarPermissions.AccessCalendars) &&
            await AuthorizationService.AuthorizeAsync(context.User, Permission, record);
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return "There is no event with that ID whose details the current user may see. Use findCalendarEvents to find the right one.";
    }
}
