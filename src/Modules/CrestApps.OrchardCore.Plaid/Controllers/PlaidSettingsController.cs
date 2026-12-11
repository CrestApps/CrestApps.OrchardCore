using System.Security.Claims;
using CrestApps.OrchardCore.Plaid.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.Plaid.Controllers;

/// <summary>
/// Checks the saved Plaid settings by asking Plaid for a link token.
/// </summary>
[Admin]
public sealed class PlaidSettingsController : Controller
{
    private readonly IAuthorizationService _authorizationService;
    private readonly PlaidConnectionTester _tester;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    public PlaidSettingsController(
        IAuthorizationService authorizationService,
        PlaidConnectionTester tester,
        INotifier notifier,
        IHtmlLocalizer<PlaidSettingsController> htmlLocalizer)
    {
        _authorizationService = authorizationService;
        _tester = tester;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Asks Plaid for a link token with the saved settings and says whether it worked.
    /// </summary>
    [HttpPost]
    [Admin("plaid/test", "PlaidSettingsTest")]
    public async Task<IActionResult> Test()
    {
        if (!await _authorizationService.AuthorizeAsync(User, PlaidPermissions.ManagePlaidSettings))
        {
            return Forbid();
        }

        var result = await _tester.TestAsync(User.FindFirstValue(ClaimTypes.NameIdentifier), HttpContext.RequestAborted);

        switch (result.Outcome)
        {
            case PlaidConnectionTestOutcome.Works:
                await _notifier.SuccessAsync(H["Plaid answered: the {0} settings work.", result.Environment.ToString()]);
                break;
            case PlaidConnectionTestOutcome.Refused:
                await _notifier.ErrorAsync(H["Plaid refused the settings: {0} {1}. Check the client id, the environment and the secret.", result.ErrorType, result.ErrorCode]);
                break;
            case PlaidConnectionTestOutcome.Unreachable:
                await _notifier.ErrorAsync(H["Plaid could not be reached from this server."]);
                break;
            default:
                await _notifier.ErrorAsync(H["Plaid is not set up: enter the client id and choose a secret that exists and holds the Plaid secret."]);
                break;
        }

        return RedirectToAction("Index", "Admin", new { area = "OrchardCore.Settings", groupId = PlaidConstants.SettingsGroupId });
    }
}
