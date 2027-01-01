using CrestApps.OrchardCore.Users.Core.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Settings;
using OrchardCore.Users;
using OrchardCore.Users.Events;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Users.Services;

/// <summary>
/// Tells a user, once at sign-in, that their account's address isn't proved and it has more than one way to sign in (a
/// password, external logins and passkeys, counted each), some of which somebody else may have added, with the link to
/// "Confirm it's you". That is every account with both a password and a login until its address is proved, which is
/// why it is said at sign-in and not on every page: only a session an e-mailed code began, and every session of an
/// account whose credentials changed in such a session, are told on every page (<see cref="Filters.EmailOwnershipNoticeFilter"/>),
/// and they are not told here too.
/// </summary>

public sealed class EmailOwnershipLoginFormEvent : LoginFormEventBase
{
    private const string CodeSignInItem = "CrestApps.EmailOwnership.CodeSignIn";

    private const string EmailedCodeSignInItem = "CrestApps.EmailOwnership.EmailedCodeSignIn";

    private readonly IEmailOwnershipConfirmationPage _confirmationPage;
    private readonly EmailSignInEligibility _eligibility;
    private readonly ISiteService _siteService;
    private readonly INotifier _notifier;
    private readonly PasswordResetPage _passwordResetPage;
    private readonly SignInManager<IUser> _signInManager;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger _logger;
    private readonly EmailCodeSignInPages _codePages;

    internal readonly IHtmlLocalizer H;

    public EmailOwnershipLoginFormEvent(
        IEmailOwnershipConfirmationPage confirmationPage,
        EmailSignInEligibility eligibility,
        ISiteService siteService,
        INotifier notifier,
        PasswordResetPage passwordResetPage,
        SignInManager<IUser> signInManager,
        IHttpContextAccessor httpContextAccessor,
        IHtmlLocalizer<EmailOwnershipLoginFormEvent> htmlLocalizer,
        ILogger<EmailOwnershipLoginFormEvent> logger,
        EmailCodeSignInPages codePages = null)
    {
        _codePages = codePages;
        _confirmationPage = confirmationPage;
        _eligibility = eligibility;
        _siteService = siteService;
        _notifier = notifier;
        _passwordResetPage = passwordResetPage;
        _signInManager = signInManager;
        _httpContextAccessor = httpContextAccessor;
        H = htmlLocalizer;
        _logger = logger;
    }

    /// <summary>
    /// Refuses a sign-in with a password, an external login or a passkey while the account's unproved credentials are
    /// held (<see cref="UserCredentialsProof.AreUnprovedCredentialsHeld"/>): the owner of the address signed in with a code
    /// and hasn't confirmed the address yet, so those credentials may be whoever registered with it. A sign-in with an
    /// e-mailed code goes ahead; confirming the address, with the password typed on that page if it is the owner's, ends
    /// the hold, and so does resetting the password from a link e-mailed to the address
    /// (<see cref="EmailOwnershipPasswordResetEvents"/>). The same gate stops an external login and a passkey, which Orchard
    /// Core sends through it too, and, through <see cref="Filters.LinkExternalLoginPolicyFilter"/>, the password typed to link
    /// an external login. A password checked without the sign-in page, as the OpenID password grant does, is held by
    /// <see cref="HeldCredentialsUserService"/>.
    /// <para>
    /// The hold still refuses when a code can't sign in to the account: it turned on two-factor sign-in, it gained a role a
    /// mailbox never signs in to (an admin-panel role, or one kept to password sign-in), the site turned local sign-in off,
    /// or the "Sign in with an email code" feature is off, which leaves no page to ask for a code on. The user is told to
    /// reset the password from the mailbox, which ends the hold and removes the external logins and passkeys nobody has
    /// proved are the owner's (other two-factor methods stay), or to contact an administrator, who can end it from the
    /// user's page (<see cref="Controllers.HeldCredentialsController"/>; review 4, Medium 4). A second factor doesn't stand
    /// in for the hold: Orchard Core's external sign-in asks for none.
    /// </para>
    /// <para>
    /// The refusal e-mails nothing, or anyone could make the site mail the owner again and again. It links to the page that
    /// mails a reset link when asked, and names only an administrator on a site where that page is missing or a new password
    /// wouldn't get the owner back in (<see cref="PasswordResetPage"/>).
    /// </para>
    /// <para>
    /// An external login the account doesn't have yet isn't refused here: Orchard Core asks for the account's password next,
    /// to link the two, and once it is right <see cref="Filters.LinkExternalLoginPolicyFilter"/> asks this policy again.
    /// </para>
    /// </summary>
    /// <param name="user">The user signing in.</param>
    public override async Task<IActionResult> ValidatingLoginAsync(IUser user)
    {
        if (user is not User account ||
            !UserCredentialsProof.AreUnprovedCredentialsHeld(account) ||
            _httpContextAccessor.HttpContext?.Items.ContainsKey(EmailedCodeSignInItem) == true ||
            await IsExternalLoginToLinkAsync())
        {
            return null;
        }

        var refusal = await HeldCredentials.GetRefusalAsync(account, _siteService, _eligibility, _codePages is not null);

        if (refusal == HeldCredentialsRefusal.SignInWithCode)
        {
            await _notifier.WarningAsync(H["This account's password and other sign-ins are paused until its owner confirms the email address. Sign in with a code e-mailed to the account, then confirm it's you; type the password there to keep it."]);

            return new RedirectToRouteResult("EmailSignIn", null);
        }

        _logger.LogWarning("A sign-in to an account whose credentials are held until its email address is confirmed was refused, and a code can't sign in to it: the account uses two-factor sign-in or holds a protected role, or signing in with a code or local sign-in is off.");

        var resetUrl = await _passwordResetPage.GetUrlAsync(_httpContextAccessor.HttpContext, account);

        await _notifier.ErrorAsync(resetUrl is not null
            ? H["This account's password and other sign-ins are paused until its owner confirms the email address. If that's you, <a href=\"{0}\" class=\"text-reset\">reset your password by email</a>, or contact an administrator.", resetUrl]
            : H["This account's password and other sign-ins are paused until its owner confirms the email address. If that's you, contact an administrator."]);

        // Without externalLoginError, the login page of a site that redirects to its only external provider challenges that
        // provider again at once, and nobody sees the notice.
        return new RedirectToRouteResult("Login", new { externalLoginError = true });
    }

    // The provider sent the browser back with a login no account has, so Orchard Core found this one by the address the
    // provider reported. On that request alone it signs nobody in then, and shows its form that asks for the password. The
    // login is looked up as Orchard Core looks it up there, and the names are its
    // ExternalAuthenticationsController.ExternalLoginCallback.
    private async Task<bool> IsExternalLoginToLinkAsync()
        => _httpContextAccessor.HttpContext is { } httpContext &&
            IsRouteValue(httpContext, "area", "OrchardCore.Users") &&
            IsRouteValue(httpContext, "controller", "ExternalAuthentications") &&
            IsRouteValue(httpContext, "action", "ExternalLoginCallback") &&
            await _signInManager.GetExternalLoginInfoAsync() is { } login &&
            await _signInManager.UserManager.FindByLoginAsync(login.LoginProvider, login.ProviderKey) is null;

    private static bool IsRouteValue(HttpContext httpContext, string name, string value)
        => string.Equals(httpContext.GetRouteValue(name) as string, value, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Marks the request as a sign-in with an e-mailed code, which held credentials don't stop.
    /// </summary>
    /// <param name="httpContext">The request.</param>
    public static void MarkEmailedCodeSignIn(HttpContext httpContext)
    {
        if (httpContext is not null)
        {
            httpContext.Items[EmailedCodeSignInItem] = true;
        }
    }

    public static void MarkCodeSignIn(HttpContext httpContext)
    {
        if (httpContext is not null)
        {
            httpContext.Items[CodeSignInItem] = true;
        }
    }

    /// <inheritdoc/>
    public override async Task LoggedInAsync(IUser user)
    {
        if (user is not User account ||
            UserCredentialsProof.CountCredentials(account) < 2 ||
            !UserCredentialsProof.HasCredentialsInDoubt(account) ||
            UserCredentialsProof.ChangedInCodeSession(account) ||
            _httpContextAccessor.HttpContext?.Items.ContainsKey(CodeSignInItem) == true)
        {
            return;
        }

        try
        {
            if (await _confirmationPage.GetUrlAsync(account) is not { } url)
            {
                return;
            }

            await _notifier.WarningAsync(H["This account has a password or other sign-ins that were added before this email address was confirmed as yours. If you didn't add them, <a href=\"{0}\">confirm it's you</a> to remove them.", url]);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Could not tell a user at sign-in that their account has sign-ins added before its email address was confirmed.");
        }
    }
}
