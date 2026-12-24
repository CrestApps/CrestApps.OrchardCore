using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Calendars.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Calendars.AI.Access;

/// <summary>
/// Checks who may create, change or delete an event category, as the Categories page does: whoever uses calendars, and a
/// category everyone shares needs the permission to manage all calendars. The tool itself keeps people to their own ones.
/// </summary>
internal sealed class ChangeCalendarCategoryPolicy : AIToolPermissionPolicy
{
    private readonly ICalendarCategoryService _categoryService;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChangeCalendarCategoryPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="categoryService">The event categories.</param>
    public ChangeCalendarCategoryPolicy(
        IAuthorizationService authorizationService,
        ICalendarCategoryService categoryService)
        : base(authorizationService)
    {
        _categoryService = categoryService;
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

        var categoryId = CalendarToolSupport.ReadRaw(context.Arguments, "categoryId");
        var category = string.IsNullOrEmpty(categoryId)
            ? null
            : await _categoryService.FindByIdAsync(categoryId, cancellationToken);
        var isShared = category?.IsShared == true || CalendarToolSupport.ReadBool(context.Arguments, "shared") == true;

        return !isShared || await AuthorizationService.AuthorizeAsync(context.User, CalendarPermissions.ManageAllCalendars)
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse("Nothing was changed: sharing a category with everyone, and changing or deleting a shared one, needs the permission to manage all calendars.");
    }
}
