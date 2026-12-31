using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Settings;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Users.Services;

/// <summary>
/// Whether a visitor finds 'Forgot your password?' on the login page and can sign in with the password they set there. A
/// message that names the reset asks here first and names an administrator otherwise (#1800).
/// </summary>
internal static class PasswordResetOffer
{
    // The route Orchard Core maps while its "Users Reset Password" feature is on. It is found from a page of another module
    // only with its area.
    private const string RouteName = "ForgotPassword";

    /// <summary>
    /// Whether the site lets users reset their password, lets them sign in with one, and shows them the login page.
    /// </summary>
    /// <param name="url">The request's URL helper.</param>
    /// <param name="siteService">The site's settings.</param>
    /// <param name="signInManager">The sign-in manager, which knows the site's external providers.</param>
    public static async Task<bool> IsMadeAsync(IUrlHelper url, ISiteService siteService, SignInManager<IUser> signInManager)
    {
        ArgumentNullException.ThrowIfNull(url);
        ArgumentNullException.ThrowIfNull(siteService);
        ArgumentNullException.ThrowIfNull(signInManager);

        if (string.IsNullOrEmpty(url.RouteUrl(RouteName, new { area = OrchardCoreFeatureIds.Users })) ||
            !(await siteService.GetSettingsAsync<ResetPasswordSettings>()).AllowResetPassword ||
            (await siteService.GetSettingsAsync<LoginSettings>()).DisableLocalLogin)
        {
            return false;
        }

        // With this option Orchard Core's login page starts the sign-in with the site's only external provider at once.
        var externalLogins = url.ActionContext.HttpContext.RequestServices.GetRequiredService<IOptionsMonitor<ExternalLoginOptions>>().CurrentValue;

        return !externalLogins.UseExternalProviderIfOnlyOneDefined ||
            (await signInManager.GetExternalAuthenticationSchemesAsync()).Count() != 1;
    }
}
