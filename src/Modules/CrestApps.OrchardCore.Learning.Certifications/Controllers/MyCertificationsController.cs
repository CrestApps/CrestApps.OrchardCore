using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Certifications.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CrestApps.OrchardCore.Learning.Certifications.Controllers;

/// <summary>
/// The signed-in learner's certifications: where they stand on each path, the certificate with its verification page,
/// and the courses that renew it.
/// </summary>
[Authorize]
public sealed class MyCertificationsController : Controller
{
    private readonly LearnerCertificationPages _pages;

    public MyCertificationsController(LearnerCertificationPages pages)
    {
        _pages = pages;
    }

    [HttpGet("learning/certifications")]
    public async Task<IActionResult> Index()
        => View(await _pages.BuildCertificationsAsync(User.FindFirstValue(ClaimTypes.NameIdentifier), HttpContext.RequestAborted));
}
