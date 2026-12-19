using System.Security.Cryptography;
using System.Text.Json;
using CrestApps.Core;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Controllers;

/// <summary>
/// Signs an email address in to its Microsoft 365 or Google mailbox with the OAuth 2.0 authorization code flow and PKCE:
/// <see cref="Start"/> sends the person to the provider, <see cref="Callback"/> takes the code back, keeps the refresh
/// token in Orchard Core Secrets and returns to the address. The PKCE verifier and the state travel in a protected,
/// short-lived cookie, never in the address the provider sees.
/// </summary>
[Feature(EmailChannelConstants.Features.OAuth)]
public sealed class EmailOAuthController : Controller
{
    /// <summary>
    /// The name of the cookie that keeps the sign-in in progress.
    /// </summary>
    public const string StateCookieName = "crestapps-email-oauth";

    private const string ProtectorPurpose = "CrestApps.Omnichannel.Messaging.Email.OAuth.State";

    private static readonly TimeSpan _stateLifetime = TimeSpan.FromMinutes(10);

    private readonly IAuthorizationService _authorizationService;
    private readonly IOmnichannelChannelEndpointManager _endpointManager;
    private readonly IEmailOAuthTokenService _tokens;
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly INotifier _notifier;
    private readonly ILogger _logger;

    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="EmailOAuthController"/> class.
    /// </summary>
    public EmailOAuthController(
        IAuthorizationService authorizationService,
        IOmnichannelChannelEndpointManager endpointManager,
        IEmailOAuthTokenService tokens,
        IDataProtectionProvider dataProtectionProvider,
        INotifier notifier,
        ILogger<EmailOAuthController> logger,
        IHtmlLocalizer<EmailOAuthController> htmlLocalizer)
    {
        _authorizationService = authorizationService;
        _endpointManager = endpointManager;
        _tokens = tokens;
        _dataProtectionProvider = dataProtectionProvider;
        _notifier = notifier;
        _logger = logger;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Sends the person to the provider to sign the address in.
    /// </summary>
    /// <param name="addressId">The address.</param>
    /// <returns>A redirect to the provider, or back to the address with what is missing.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Admin("omnichannel/email/oauth/start/{addressId}", "EmailOAuthStart")]
    public async Task<IActionResult> Start(string addressId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, OmnichannelConstants.Permissions.ManageChannelEndpoints))
        {
            return Forbid();
        }

        var address = string.IsNullOrEmpty(addressId) ? null : await _endpointManager.FindByIdAsync(addressId, HttpContext.RequestAborted);

        if (address is null)
        {
            return NotFound();
        }

        var connection = address.TryGet<EmailAddressSettings>(out var settings) ? settings.OAuth : null;

        if (connection is not { IsConfigured: true })
        {
            await _notifier.WarningAsync(H["Choose the provider and the app registration on the address's 'Email' tab and save it, then sign in."]);

            return BackToAddress(addressId);
        }

        var state = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var verifier = EmailOAuthTokenService.NewCodeVerifier();
        var url = await _tokens.CreateAuthorizationUrlAsync(connection, CallbackUrl(), state, verifier, HttpContext.RequestAborted);

        if (url is null)
        {
            await _notifier.WarningAsync(H["The app registration of the address could not be read. Check that its data connection has a client ID and a client secret."]);

            return BackToAddress(addressId);
        }

        var payload = JsonSerializer.Serialize(new SignInState(addressId, state, verifier, User.Identity?.Name));
        var protector = _dataProtectionProvider.CreateProtector(ProtectorPurpose).ToTimeLimitedDataProtector();

        Response.Cookies.Append(StateCookieName, protector.Protect(payload, _stateLifetime), new CookieOptions
        {
            HttpOnly = true,
            Secure = Request.IsHttps,

            // The provider sends the person back with a top-level GET, which Lax cookies come along with.
            SameSite = SameSiteMode.Lax,
            MaxAge = _stateLifetime,
            Path = Request.PathBase.HasValue ? Request.PathBase.Value : "/",
        });

        return Redirect(url);
    }

    /// <summary>
    /// Takes the provider's answer: redeems the code, keeps the refresh token and returns to the address.
    /// </summary>
    /// <param name="code">The authorization code.</param>
    /// <param name="state">The state the sign-in started with.</param>
    /// <param name="error">The provider's error, when the person refused or the sign-in failed.</param>
    /// <returns>A redirect to the address.</returns>
    [HttpGet]
    [Admin("omnichannel/email/oauth/callback", "EmailOAuthCallback")]
    public async Task<IActionResult> Callback(string code, string state, string error)
    {
        if (!await _authorizationService.AuthorizeAsync(User, OmnichannelConstants.Permissions.ManageChannelEndpoints))
        {
            return Forbid();
        }

        var signIn = ReadState();

        Response.Cookies.Delete(StateCookieName, new CookieOptions { Path = Request.PathBase.HasValue ? Request.PathBase.Value : "/" });

        // A callback that does not match the sign-in this browser started (another person's, a replay, a forged link) is
        // refused before anything is sent to the provider.
        if (signIn is null
            || string.IsNullOrEmpty(state)
            || !CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(state), System.Text.Encoding.UTF8.GetBytes(signIn.State))
            || !string.Equals(signIn.UserName, User.Identity?.Name, StringComparison.Ordinal))
        {
            await _notifier.ErrorAsync(H["The sign-in could not be completed: it expired or was started elsewhere. Start it again from the address."]);

            return signIn is null ? RedirectToRoute("OmnichannelChannelEndpointsIndex") : BackToAddress(signIn.AddressId);
        }

        if (!string.IsNullOrEmpty(error))
        {
            _logger.LogWarning("The OAuth sign-in of email address '{AddressId}' was refused by the provider: {Error}.", signIn.AddressId.SanitizeLogValue(), error.SanitizeLogValue());
            await _notifier.ErrorAsync(H["The provider refused the sign-in ({0}).", error]);

            return BackToAddress(signIn.AddressId);
        }

        var address = await _endpointManager.FindByIdAsync(signIn.AddressId, HttpContext.RequestAborted);

        if (address is null)
        {
            return NotFound();
        }

        var result = await _tokens.RedeemCodeAsync(address, code, signIn.Verifier, CallbackUrl(), HttpContext.RequestAborted);

        if (!result.Succeeded)
        {
            await _notifier.ErrorAsync(H["The sign-in could not be completed: {0}", result.Error]);

            return BackToAddress(signIn.AddressId);
        }

        await _endpointManager.UpdateAsync(address, cancellationToken: HttpContext.RequestAborted);
        await _notifier.SuccessAsync(H["The address is signed in to the mailbox {0}.", result.Account ?? string.Empty]);

        return BackToAddress(signIn.AddressId);
    }

    private SignInState ReadState()
    {
        if (!Request.Cookies.TryGetValue(StateCookieName, out var cookie) || string.IsNullOrEmpty(cookie))
        {
            return null;
        }

        try
        {
            var protector = _dataProtectionProvider.CreateProtector(ProtectorPurpose).ToTimeLimitedDataProtector();

            return JsonSerializer.Deserialize<SignInState>(protector.Unprotect(cookie));
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException)
        {
            return null;
        }
    }

    // The callback address registered with the provider: the site's own, on the scheme and host the person uses.
    private string CallbackUrl()
        => Url.RouteUrl("EmailOAuthCallback", values: null, protocol: Request.Scheme, host: Request.Host.Value);

    private RedirectToRouteResult BackToAddress(string addressId)
        => RedirectToRoute("OmnichannelChannelEndpointsEdit", new { id = addressId });

    private sealed record SignInState(string AddressId, string State, string Verifier, string UserName);
}
