using CrestApps.OrchardCore.Psa.Services;
using CrestApps.OrchardCore.Psa.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Psa.Controllers;

/// <summary>
/// The Get Started page: what to set up on a new PSA site, each step linking to its page and showing whether it is
/// done. It is not in the menu; Settings > PSA and the PSA pages' empty states link to it.
/// </summary>
[Admin]
public sealed class GetStartedController : Controller
{
    private readonly PsaChecklist _checklist;
    private readonly IAuthorizationService _authorizationService;

    public GetStartedController(PsaChecklist checklist, IAuthorizationService authorizationService)
    {
        _checklist = checklist;
        _authorizationService = authorizationService;
    }

    [Admin("psa/get-started", "PsaGetStarted")]
    public async Task<IActionResult> Index()
    {
        if (!await _authorizationService.AuthorizeAsync(User, PsaPermissions.ManagePsaSettings))
        {
            return Forbid();
        }

        return View(new PsaGetStartedViewModel
        {
            Items = await _checklist.BuildAsync(Url, HttpContext.RequestAborted),
        });
    }
}
