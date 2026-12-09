using System.Security.Claims;
using System.Text;
using CrestApps.OrchardCore.Learning.Credentials.Models;
using CrestApps.OrchardCore.Learning.Credentials.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CrestApps.OrchardCore.Learning.Credentials.Controllers;

/// <summary>
/// My credentials: the learner's own awards, with downloads of the credential, the share link and the choice to show
/// their name on the public page.
/// </summary>
[Authorize]
public sealed class MyCredentialsController : Controller
{
    private readonly ICredentialAwardService _awards;
    private readonly LearnerCredentials _credentials;
    private readonly IAuthorizationService _authorizationService;

    /// <summary>
    /// Initializes a new instance of the <see cref="MyCredentialsController"/> class.
    /// </summary>
    /// <param name="awards">The award service.</param>
    /// <param name="credentials">The learner's own credentials.</param>
    /// <param name="authorizationService">The authorization service.</param>
    public MyCredentialsController(
        ICredentialAwardService awards,
        LearnerCredentials credentials,
        IAuthorizationService authorizationService)
    {
        _awards = awards;
        _credentials = credentials;
        _authorizationService = authorizationService;
    }

    /// <summary>
    /// The learner's credentials.
    /// </summary>
    /// <returns>The page.</returns>
    [HttpGet("learning/credentials", Name = "LearningMyCredentials")]
    public async Task<IActionResult> Index()
    {
        if (!await _authorizationService.AuthorizeAsync(User, LearningPermissions.AccessLearning))
        {
            return Forbid();
        }

        var model = await _credentials.BuildAsync(UserId(), HttpContext.RequestAborted);

        return View(model);
    }

    /// <summary>
    /// Downloads one of the learner's credentials in JSON-LD or as the signed JSON Web Token.
    /// </summary>
    /// <param name="id">The award id.</param>
    /// <param name="format"><c>json</c> or <c>jwt</c>.</param>
    /// <returns>The file.</returns>
    [HttpGet("learning/credentials/mine/{id}/{format}")]
    public async Task<IActionResult> Download(string id, string format)
    {
        var award = await OwnAwardAsync(id);

        if (award is null || string.IsNullOrEmpty(award.Credential) || format is not ("json" or "jwt"))
        {
            return NotFound();
        }

        var name = FileName(award.Achievement?.Name);

        Response.Headers.XContentTypeOptions = "nosniff";

        return format == "json"
            ? File(Encoding.UTF8.GetBytes(award.Credential), CredentialsConstants.OpenBadges.JsonLdMediaType, name + ".json")
            : File(Encoding.ASCII.GetBytes(award.Jwt), CredentialsConstants.OpenBadges.JwtMediaType, name + ".jwt");
    }

    /// <summary>
    /// Sets whether the learner's name shows on the public verification page of one of their credentials.
    /// </summary>
    /// <param name="id">The award id.</param>
    /// <param name="showName">Whether the name shows.</param>
    /// <returns>My credentials.</returns>
    [HttpPost("learning/credentials/mine/{id}/show-name")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ShowName(string id, bool showName)
    {
        if (await OwnAwardAsync(id) is null)
        {
            return NotFound();
        }

        await _awards.SetShowNameAsync(id, UserId(), showName, HttpContext.RequestAborted);

        return RedirectToRoute("LearningMyCredentials");
    }

    private Task<CredentialAward> OwnAwardAsync(string id)
        => _credentials.FindOwnAsync(User, id, HttpContext.RequestAborted);

    private string UserId()
        => User.FindFirstValue(ClaimTypes.NameIdentifier);

    private static string FileName(string name)
        => LearnerCredentials.FileName(name);
}
