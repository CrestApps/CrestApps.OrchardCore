using CrestApps.OrchardCore.Dispatch.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Dispatch.Controllers;

/// <summary>
/// The field service Get Started checklist: each part of the setup in order, with what is there now. It opens from the
/// dispatch board, not the menu. <see cref="FieldServiceSetupChecklist"/> builds it.
/// </summary>
public sealed class FieldServiceSetupController : Controller
{
    private readonly IAuthorizationService _authorizationService;

    /// <summary>
    /// Initializes a new instance of the <see cref="FieldServiceSetupController"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public FieldServiceSetupController(IAuthorizationService authorizationService)
    {
        _authorizationService = authorizationService;
    }

    /// <summary>
    /// Shows the checklist.
    /// </summary>
    /// <param name="checklist">The checklist builder.</param>
    /// <returns>The page.</returns>
    [Admin("dispatch/get-started", "FieldServiceGetStarted")]
    public async Task<IActionResult> Index([FromServices] FieldServiceSetupChecklist checklist)
    {
        if (!await _authorizationService.AuthorizeAsync(User, DispatchPermissions.ManageDispatchSettings))
        {
            return Forbid();
        }

        var model = await checklist.BuildAsync(
            (action, controller, values) => Url.Action(action, controller, new RouteValueDictionary(values)),
            path => Url.Content(path),
            HttpContext.RequestAborted);

        return View(model);
    }
}
