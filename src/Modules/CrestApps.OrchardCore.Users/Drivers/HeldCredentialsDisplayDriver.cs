using CrestApps.OrchardCore.Users.Core.Services;
using CrestApps.OrchardCore.Users.Services;
using CrestApps.OrchardCore.Users.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Users.Drivers;

/// <summary>
/// Tells staff, on a user's page, that the user's password and other sign-ins are paused until the email address is
/// confirmed, with a button that ends the pause (<see cref="Controllers.HeldCredentialsController"/>).
/// </summary>
internal sealed class HeldCredentialsDisplayDriver : DisplayDriver<User>
{
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public HeldCredentialsDisplayDriver(IAuthorizationService authorizationService, IHttpContextAccessor httpContextAccessor)
    {
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
    }

    public override async Task<IDisplayResult> EditAsync(User user, BuildEditorContext context)
    {
        if (!UserCredentialsProof.AreUnprovedCredentialsHeld(user) ||
            !await HeldCredentials.CanReleaseAsync(_authorizationService, _httpContextAccessor.HttpContext?.User, user))
        {
            return null;
        }

        return Initialize<HeldCredentialsViewModel>("UserHeldCredentials_Edit", model =>
        {
            model.UserId = user.UserId;
            model.Email = user.Email;
        }).Location("Content:0");
    }
}
