using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Drivers;

/// <summary>
/// Adds Payment authorizations to the user menu of a user who may manage their own.
/// </summary>
internal sealed class PaymentAuthorizationsUserMenuDisplayDriver : DisplayDriver<UserMenu>
{
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public PaymentAuthorizationsUserMenuDisplayDriver(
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

        if (principal is null || !await _authorizationService.AuthorizeAsync(principal, PaymentAuthorizationsPermissions.ManageOwnPaymentAuthorizations))
        {
            return null;
        }

        return View("UserMenuItems__PaymentAuthorizations", model)
            .Location("Detail", "Content:3.7")
            .Differentiator("PaymentAuthorizations");
    }
}
