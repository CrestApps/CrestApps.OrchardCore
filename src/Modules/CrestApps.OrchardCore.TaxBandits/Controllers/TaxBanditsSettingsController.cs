using CrestApps.OrchardCore.TaxBandits.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.TaxBandits.Controllers;

/// <summary>
/// Checks the saved TaxBandits keys by signing in with them.
/// </summary>
[Admin]
public sealed class TaxBanditsSettingsController : Controller
{
    private readonly IAuthorizationService _authorizationService;
    private readonly TaxBanditsKeysReader _keys;
    private readonly TaxBanditsClient _client;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    public TaxBanditsSettingsController(
        IAuthorizationService authorizationService,
        TaxBanditsKeysReader keys,
        TaxBanditsClient client,
        INotifier notifier,
        IHtmlLocalizer<TaxBanditsSettingsController> htmlLocalizer)
    {
        _authorizationService = authorizationService;
        _keys = keys;
        _client = client;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Signs in to TaxBandits with the saved keys and says whether it worked. Nothing is filed.
    /// </summary>
    [HttpPost]
    [Admin("taxbandits/test", "TaxBanditsSettingsTest")]
    public async Task<IActionResult> Test()
    {
        if (!await _authorizationService.AuthorizeAsync(User, TaxBanditsPermissions.ManageTaxBanditsSettings))
        {
            return Forbid();
        }

        await TestAsync(isTest: false, H["live account"].Value);
        await TestAsync(isTest: true, H["sandbox"].Value);

        return RedirectToAction("Index", "Admin", new { area = "OrchardCore.Settings", groupId = TaxBanditsConstants.SettingsGroupId });
    }

    private async Task TestAsync(bool isTest, string account)
    {
        if (await _keys.GetAsync(isTest) is not { } keys)
        {
            await _notifier.WarningAsync(H["The {0} has no keys.", account]);

            return;
        }

        try
        {
            await _client.SignInAsync(keys, fresh: true, HttpContext.RequestAborted);
            await _notifier.SuccessAsync(H["TaxBandits answered: the keys of the {0} work.", account]);
        }
        catch (TaxBanditsSignInException exception)
        {
            await _notifier.ErrorAsync(H["TaxBandits refused the keys of the {0}: {1}", account, exception.Answer]);
        }
        catch (Exception exception) when (!HttpContext.RequestAborted.IsCancellationRequested && exception is not OutOfMemoryException)
        {
            await _notifier.ErrorAsync(H["TaxBandits could not be reached for the {0}. Try again later.", account]);
        }
    }
}
