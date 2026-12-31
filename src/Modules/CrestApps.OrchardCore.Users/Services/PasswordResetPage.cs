using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using OrchardCore.Settings;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Users.Services;

/// <summary>
/// Orchard Core's page behind 'Forgot your password?', which e-mails a link to set a new password. A user is sent there
/// only where Orchard Core's own login page offers it: the "Users Reset Password" feature is on, which maps the page's
/// route, its setting lets users reset their password (the page answers 404 otherwise), and local sign-in is on. With local
/// sign-in off the login page takes no password, and the reset removes the external logins nobody proved, so it could leave
/// the owner of a held account with nothing to sign in with.
/// </summary>
internal static class PasswordResetPage
{
    /// <summary>
    /// The route name of the page.
    /// </summary>
    public const string RouteName = "ForgotPassword";

    /// <summary>
    /// Gets the page's address.
    /// </summary>
    /// <param name="siteService">The site's settings, which can turn password reset or local sign-in off.</param>
    /// <param name="linkGenerator">The link generator, which knows the route while the feature is on.</param>
    /// <param name="httpContext">The request, whose tenant prefix the address keeps.</param>
    /// <returns>The address, or <see langword="null"/> when a password reset doesn't let a user sign in on this site.</returns>
    public static async Task<string> GetUrlAsync(ISiteService siteService, LinkGenerator linkGenerator, HttpContext httpContext)
    {
        if (httpContext is null ||
            !(await siteService.GetSettingsAsync<ResetPasswordSettings>()).AllowResetPassword ||
            (await siteService.GetSettingsAsync<LoginSettings>()).DisableLocalLogin)
        {
            return null;
        }

        return linkGenerator.GetPathByRouteValues(httpContext, RouteName);
    }
}
