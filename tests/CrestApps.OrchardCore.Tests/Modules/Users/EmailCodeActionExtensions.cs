using CrestApps.OrchardCore.Users.Controllers;
using CrestApps.OrchardCore.Users.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Modules.Users;

/// <summary>
/// Posts a code as MVC does, which gives the actions their services from the request.
/// </summary>
internal static class EmailCodeActionExtensions
{
    public static Task<IActionResult> Code(this EmailSignInController controller, EmailSignInViewModel model)
        => controller.Code(model, controller.HttpContext.RequestServices.GetRequiredService<PasswordResetPage>());

    public static Task<IActionResult> ConfirmCode(this EmailOwnershipController controller, EmailSignInViewModel model)
        => controller.ConfirmCode(model, controller.HttpContext.RequestServices.GetRequiredService<PasswordResetPage>());
}
