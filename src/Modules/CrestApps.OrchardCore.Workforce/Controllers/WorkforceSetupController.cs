using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Workforce.Controllers;

/// <summary>
/// Shows the Workforce Get Started checklist.
/// </summary>
public sealed class WorkforceSetupController(IAuthorizationService authorizationService, WorkforceSetupChecklist checklist) : Controller
{
    /// <summary>
    /// Shows the checklist.
    /// </summary>
    /// <returns>The page.</returns>
    [Admin("workforce/get-started", "WorkforceGetStarted")]
    public async Task<IActionResult> Index()
    {
        if (!await authorizationService.AuthorizeAsync(User, WorkforcePermissions.ManageTeams))
        {
            return Forbid();
        }

        return View(await checklist.BuildAsync(Url, HttpContext.RequestAborted));
    }
}
