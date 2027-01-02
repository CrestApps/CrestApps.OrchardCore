using CrestApps.OrchardCore.Learning.Moodle.Core.Addresses;
using CrestApps.OrchardCore.Learning.Moodle.Services;
using CrestApps.OrchardCore.Learning.Moodle.ViewModels;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.Modules;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Learning.Moodle.Controllers;

/// <summary>
/// Answers the old addresses of a Moodle site that moved here.
/// </summary>
[Feature(MoodleConstants.AddressesFeature)]
public sealed class MoodleAddressesController : Controller
{
    private readonly MoodleAddressSites _sites;
    private readonly MoodleAddressResolver _resolver;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleAddressesController"/> class.
    /// </summary>
    /// <param name="sites">The Moodle sites that moved here.</param>
    /// <param name="resolver">Finds the page an address stands for.</param>
    public MoodleAddressesController(
        MoodleAddressSites sites,
        MoodleAddressResolver resolver)
    {
        _sites = sites;
        _resolver = resolver;
    }

    /// <summary>
    /// Leads to the page an old address stands for, or explains why there is none.
    /// </summary>
    /// <returns>A permanent redirect within this site, or the page that explains.</returns>
    [AcceptVerbs("GET", "HEAD", Route = "{**address:" + MoodleAddressConstraint.Name + "}", Order = MoodleAddressConstraint.Order)]
    [RateLimitGroup(MoodleConstants.AddressesRateLimitGroup)]
    public async Task<IActionResult> Index()
    {
        if (await _sites.ReadAsync(Request, HttpContext.RequestAborted) is not { } address)
        {
            return NotFound();
        }

        // What a visitor may see is for them alone, and it can change.
        Response.Headers.CacheControl = "private, no-cache, no-store";
        Response.Headers["X-Robots-Tag"] = "noindex";

        var answer = await _resolver.ResolveAsync(address, User, Url, HttpContext.RequestAborted);

        if (Url.IsLocalUrl(answer.Url))
        {
            return LocalRedirectPermanent(answer.Url);
        }

        var isSignedIn = User.Identity?.IsAuthenticated == true;

        return View(new MoodleAddressViewModel
        {
            Kind = address.Kind,
            CourseTitle = answer.Course?.DisplayText,
            CourseUrl = answer.Course is null ? null : await _resolver.GetUrlAsync(answer.Course, Url),
            ArchiveUrl = answer.ArchiveItemId is null ? null : Url.Action("Details", "MoodleArchive", new { area = MoodleConstants.ModuleId, id = answer.ArchiveItemId }),
            SignInUrl = isSignedIn ? null : Url.Action("Login", "Account", new { area = OrchardCoreFeatureIds.Users, returnUrl = Request.PathBase + Request.Path + Request.QueryString }),
            LearningUrl = isSignedIn ? Url.RouteUrl("LearningMyLearning") : null,
            CatalogUrl = Url.RouteUrl("LearningCatalog"),
        });
    }
}
