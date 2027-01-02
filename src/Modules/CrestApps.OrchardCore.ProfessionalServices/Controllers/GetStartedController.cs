using CrestApps.OrchardCore.ProfessionalServices.Services;
using CrestApps.OrchardCore.ProfessionalServices.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.ProfessionalServices.Controllers;

/// <summary>
/// The Get Started page: what to set up on a new professional services site, each step linking to its page and showing whether it is
/// done. It is not in the menu; Settings > Professional services and the professional services pages' empty states link to it.
/// </summary>
[Admin]
public sealed class GetStartedController : Controller
{
    private readonly ProfessionalServicesChecklist _checklist;
    private readonly IAuthorizationService _authorizationService;

    public GetStartedController(ProfessionalServicesChecklist checklist, IAuthorizationService authorizationService)
    {
        _checklist = checklist;
        _authorizationService = authorizationService;
    }

    [Admin("professional-services/get-started", "ProfessionalServicesGetStarted")]
    public async Task<IActionResult> Index()
    {
        if (!await _authorizationService.AuthorizeAsync(User, ProfessionalServicesPermissions.ManageProfessionalServicesSettings))
        {
            return Forbid();
        }

        return View(new ProfessionalServicesGetStartedViewModel
        {
            Items = await _checklist.BuildAsync(Url, HttpContext.RequestAborted),
        });
    }
}
