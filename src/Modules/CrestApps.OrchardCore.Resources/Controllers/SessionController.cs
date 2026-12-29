using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CrestApps.OrchardCore.Resources.Controllers;

/// <summary>
/// The page a person lands on after they signed in from the notice of a page whose session ended.
/// </summary>
[Authorize]
public sealed class SessionController : Controller
{
    /// <summary>
    /// Says the person is signed in and can go back to the page they were using.
    /// </summary>
    [HttpGet]
    [Route("session/signed-in")]
    public IActionResult SignedIn()
        => View();
}
