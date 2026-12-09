using CrestApps.OrchardCore.Learning.Credentials.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Learning.Credentials.Controllers;

/// <summary>
/// The public page that proves a credential from its code: it checks the signature, the expiry and the revocation
/// status on the server and shows the result, the achievement and the issuer, and the recipient's name only when the
/// recipient chose to show it.
/// </summary>
public sealed class CredentialVerificationController : Controller
{
    private readonly CredentialVerificationPage _page;

    /// <summary>
    /// Initializes a new instance of the <see cref="CredentialVerificationController"/> class.
    /// </summary>
    /// <param name="page">The builder of the verification page.</param>
    public CredentialVerificationController(CredentialVerificationPage page)
    {
        _page = page;
    }

    /// <summary>
    /// Shows the verification of a credential.
    /// </summary>
    /// <param name="publicId">The award's public code.</param>
    /// <returns>The page.</returns>
    [HttpGet("learning/credentials/verify/{publicId}")]
    [RateLimitGroup(CredentialsConstants.RateLimitGroup)]
    public async Task<IActionResult> Index(string publicId)
    {
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        Response.Headers.XContentTypeOptions = "nosniff";

        var (model, found) = await _page.BuildAsync(publicId, HttpContext.RequestAborted);

        if (!found)
        {
            Response.StatusCode = StatusCodes.Status404NotFound;
        }

        return View(model);
    }
}
