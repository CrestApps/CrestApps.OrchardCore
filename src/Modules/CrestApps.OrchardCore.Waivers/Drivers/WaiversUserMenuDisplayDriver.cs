using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Waivers.Drivers;

/// <summary>
/// Adds My Waivers to the user menu of a user who may sign waivers.
/// </summary>
internal sealed class WaiversUserMenuDisplayDriver : DisplayDriver<UserMenu>
{
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public WaiversUserMenuDisplayDriver(
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor)
    {
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> DisplayAsync(UserMenu model, BuildDisplayContext context)
    {
        var principal = _httpContextAccessor.HttpContext?.User;

        if (principal is null || !await _authorizationService.AuthorizeAsync(principal, WaiversPermissions.SignWaivers))
        {
            return null;
        }

        return View("UserMenuItems__Waivers", model)
            .Location("Detail", "Content:3.6")
            .Differentiator("Waivers");
    }
}
