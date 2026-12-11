using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using CrestApps.OrchardCore.Learning.Certifications.Services;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Certifications.Controllers;

/// <summary>
/// The signed-in learner's competencies: the skills they hold today, by framework (the skill category), with the
/// level and the days they count. Skills given by hand, by a workflow or by completing learning all show.
/// </summary>
[Authorize]
[Feature(CertificationsConstants.Features.Competencies)]
public sealed class MyCompetenciesController : Controller
{
    private readonly LearnerCompetenciesPage _page;

    public MyCompetenciesController(LearnerCompetenciesPage page)
    {
        _page = page;
    }

    [HttpGet("learning/competencies")]
    public async Task<IActionResult> Index()
        => View(await _page.BuildAsync(User.FindFirstValue(ClaimTypes.NameIdentifier), HttpContext.RequestAborted));
}
