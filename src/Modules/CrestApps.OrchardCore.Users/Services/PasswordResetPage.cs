using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using OrchardCore.Settings;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Users.Services;

/// <summary>
/// Orchard Core's page behind 'Forgot your password?', which e-mails a link to set a new password. A site has it when the
/// "Users Reset Password" feature is on, which maps the page's route, and its setting lets users reset their password; the page
/// answers 404 otherwise. Whoever sends a user there asks here first, so a link never leads to a page that is not there.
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
    /// <param name="siteService">The site's settings, which can turn password reset off.</param>
    /// <param name="linkGenerator">The link generator, which knows the route while the feature is on.</param>
    /// <param name="httpContext">The request, whose tenant prefix the address keeps.</param>
    /// <returns>The address, or <see langword="null"/> when the site has no such page.</returns>
    public static async Task<string> GetUrlAsync(ISiteService siteService, LinkGenerator linkGenerator, HttpContext httpContext)
        => httpContext is not null && (await siteService.GetSettingsAsync<ResetPasswordSettings>()).AllowResetPassword
            ? linkGenerator.GetPathByRouteValues(httpContext, RouteName)
            : null;
}
