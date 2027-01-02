using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using OrchardCore.Settings;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Users.Services;

/// <summary>
/// Orchard Core's page behind 'Forgot your password?', which e-mails a link to set a new password. A user is sent there
/// only where a new password gets them back in:
/// <list type="bullet">
/// <item><description>The page is there: the "Users Reset Password" feature is on, which maps its route, and its setting
/// lets users reset their password (it answers 404 otherwise).</description></item>
/// <item><description>A normal visit to the login page shows the password form: local sign-in is on, and the page doesn't
/// go to the site's only external provider by itself.</description></item>
/// </list>
/// The reset of a held account removes the external logins nobody proved, so where a normal visit doesn't show the password
/// form it could leave the owner with nothing to sign in with.
/// </summary>
public sealed class PasswordResetPage
{
    /// <summary>
    /// The route name of the page. It is found from a page of another module only with its area.
    /// </summary>
    public const string RouteName = "ForgotPassword";

    private readonly ISiteService _siteService;
    private readonly SignInManager<IUser> _signInManager;
    private readonly IOptionsMonitor<ExternalLoginOptions> _externalLoginOptions;
    private readonly LinkGenerator _linkGenerator;
    private readonly PasskeySecondFactor _passkeySecondFactor;

    /// <summary>
    /// Initializes a new instance of the <see cref="PasswordResetPage"/> class.
    /// </summary>
    /// <param name="siteService">The site's settings, which can turn password reset or local sign-in off.</param>
    /// <param name="signInManager">The sign-in manager, which knows the site's external providers.</param>
    /// <param name="externalLoginOptions">Whether the login page goes to the only external provider by itself.</param>
    /// <param name="linkGenerator">The link generator, which knows the route while the feature is on.</param>
    /// <param name="passkeySecondFactor">Tells whether a passkey is an account's only second factor.</param>
    public PasswordResetPage(
        ISiteService siteService,
        SignInManager<IUser> signInManager,
        IOptionsMonitor<ExternalLoginOptions> externalLoginOptions,
        LinkGenerator linkGenerator,
        PasskeySecondFactor passkeySecondFactor)
    {
        _siteService = siteService;
        _signInManager = signInManager;
        _externalLoginOptions = externalLoginOptions;
        _linkGenerator = linkGenerator;
        _passkeySecondFactor = passkeySecondFactor;
    }

    /// <summary>
    /// Gets the page's address for the owner of a held account, whose hold a reset ends.
    /// </summary>
    /// <param name="httpContext">The request, whose tenant prefix the address keeps.</param>
    /// <param name="account">The account, whose credentials are held.</param>
    /// <returns>The address, or <see langword="null"/> when a password reset doesn't let a user sign in on this site, or
    /// doesn't end the hold because a passkey is the account's only second factor.</returns>
    public async Task<string> GetUrlAsync(HttpContext httpContext, User account)
        => await _passkeySecondFactor.IsTheOnlyOneAsync(account)
            ? null
            : await GetUrlAsync(httpContext);

    /// <summary>
    /// Gets the page's address.
    /// </summary>
    /// <param name="httpContext">The request, whose tenant prefix the address keeps.</param>
    /// <returns>The address, or <see langword="null"/> when a password reset doesn't let a user sign in on this site.</returns>
    public async Task<string> GetUrlAsync(HttpContext httpContext)
    {
        if (httpContext is null ||
            !await LetsPeopleInAsync(_siteService, _signInManager, _externalLoginOptions.CurrentValue))
        {
            return null;
        }

        return _linkGenerator.GetPathByRouteValues(httpContext, RouteName, new { area = OrchardCoreFeatureIds.Users });
    }

    /// <summary>
    /// Whether the site's settings let users reset their password, and a normal visit to the login page shows the password
    /// form, so that the new password lets them in.
    /// </summary>
    /// <param name="siteService">The site's settings.</param>
    /// <param name="signInManager">The sign-in manager, which knows the site's external providers.</param>
    /// <param name="externalLogins">Whether the login page goes to the only external provider by itself.</param>
    /// <returns><see langword="true"/> when they do.</returns>
    public static async Task<bool> LetsPeopleInAsync(ISiteService siteService, SignInManager<IUser> signInManager, ExternalLoginOptions externalLogins)
        => (await siteService.GetSettingsAsync<ResetPasswordSettings>()).AllowResetPassword &&
            !(await siteService.GetSettingsAsync<LoginSettings>()).DisableLocalLogin &&

            // The condition Orchard Core's login page has for its automatic redirect.
            !(externalLogins.UseExternalProviderIfOnlyOneDefined && (await signInManager.GetExternalAuthenticationSchemesAsync()).Count() == 1);
}
