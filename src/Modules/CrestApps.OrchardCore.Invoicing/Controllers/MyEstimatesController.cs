using System.Security.Claims;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Invoicing.Controllers;

/// <summary>
/// The customer's estimates (quotes) in the client portal. Each opens on the estimate's signed page, where it is accepted,
/// signed or declined; another customer's estimate is not found.
/// </summary>
[Authorize]
[Feature(InvoicingConstants.Features.Estimates)]
public sealed class MyEstimatesController : Controller
{
    /// <summary>
    /// The route of the list.
    /// </summary>
    public const string RouteName = "InvoicingMyEstimates";

    private readonly EstimatePortalService _portal;
    private readonly IAuthorizationService _authorizationService;

    /// <summary>
    /// Initializes a new instance of the <see cref="MyEstimatesController"/> class.
    /// </summary>
    public MyEstimatesController(EstimatePortalService portal, IAuthorizationService authorizationService)
    {
        _portal = portal;
        _authorizationService = authorizationService;
    }

    /// <summary>
    /// Lists the customer's estimates.
    /// </summary>
    [HttpGet("my-estimates", Name = RouteName)]
    public async Task<IActionResult> Index()
        => await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.ViewOwnInvoices)
            ? View(await _portal.ListAsync(User.FindFirstValue(ClaimTypes.NameIdentifier), HttpContext.RequestAborted))
            : Forbid();

    /// <summary>
    /// Opens one of the customer's estimates on its signed page.
    /// </summary>
    [HttpGet("my-estimates/{estimateId}")]
    public async Task<IActionResult> Open(string estimateId, [FromServices] EstimateShareLinkService links)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.ViewOwnInvoices) ||
            await _portal.FindAsync(User.FindFirstValue(ClaimTypes.NameIdentifier), estimateId, HttpContext.RequestAborted) is not { } estimate)
        {
            return NotFound();
        }

        return RedirectToRoute(InvoicingConstants.RouteNames.EstimateView, new { area = InvoicingConstants.Features.Area, controller = "Estimate", action = "Show", token = await links.CreateTokenAsync(estimate) });
    }
}
