using System.Security.Claims;
using CrestApps.OrchardCore.Agreements.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CrestApps.OrchardCore.Agreements.Controllers;

/// <summary>
/// The agreements of the customer's accounts and the balances of their entitlements, for the client portal. Only the
/// accounts the signed-in user is a member of; another account's agreement is not found.
/// </summary>
[Authorize]
public sealed class MyAgreementsController : Controller
{
    /// <summary>
    /// The route of the list.
    /// </summary>
    public const string RouteName = "AgreementsMyAgreements";

    private readonly AgreementPortalService _portal;

    /// <summary>
    /// Initializes a new instance of the <see cref="MyAgreementsController"/> class.
    /// </summary>
    public MyAgreementsController(AgreementPortalService portal)
    {
        _portal = portal;
    }

    /// <summary>
    /// Lists the agreements of the user's accounts.
    /// </summary>
    [HttpGet("account/agreements", Name = RouteName)]
    public async Task<IActionResult> Index()
        => View(await _portal.ListAsync(User.FindFirstValue(ClaimTypes.NameIdentifier), HttpContext.RequestAborted));

    /// <summary>
    /// Shows one agreement with its balances.
    /// </summary>
    [HttpGet("account/agreements/{agreementId}")]
    public async Task<IActionResult> Show(string agreementId)
        => await _portal.FindAsync(User.FindFirstValue(ClaimTypes.NameIdentifier), agreementId, HttpContext.RequestAborted) is { } agreement
            ? View(agreement)
            : NotFound();
}
