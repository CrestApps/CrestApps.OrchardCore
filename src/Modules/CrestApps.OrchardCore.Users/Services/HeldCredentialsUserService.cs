using System.Security.Claims;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Settings;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using OrchardCore.Users.Services;

namespace CrestApps.OrchardCore.Users.Services;

/// <summary>
/// Refuses a held password (<see cref="HeldCredentials"/>) where Orchard Core checks one without the sign-in page and so
/// without its login events: the OpenID server's password grant calls <see cref="AuthenticateAsync"/> and issues a token
/// for the user it returns. Everything else goes to the service it wraps.
/// </summary>
internal sealed class HeldCredentialsUserService : IUserService
{
    private readonly IUserService _inner;
    private readonly ISiteService _siteService;
    private readonly EmailSignInEligibility _eligibility;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="HeldCredentialsUserService"/> class.
    /// </summary>
    /// <param name="inner">The service to wrap.</param>
    /// <param name="siteService">The site's settings.</param>
    /// <param name="eligibility">Who may sign in with a code.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    /// <param name="logger">The logger.</param>
    public HeldCredentialsUserService(
        IUserService inner,
        ISiteService siteService,
        EmailSignInEligibility eligibility,
        IStringLocalizer<HeldCredentialsUserService> stringLocalizer,
        ILogger<HeldCredentialsUserService> logger)
    {
        _inner = inner;
        _siteService = siteService;
        _eligibility = eligibility;
        S = stringLocalizer;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<IUser> AuthenticateAsync(string usernameOrEmail, string password, Action<string, string> reportError)
    {
        var user = await _inner.AuthenticateAsync(usernameOrEmail, password, reportError);

        // Checked after the password, so only someone who knows it learns that the account's credentials are held.
        if (user is not User account || await HeldCredentials.GetRefusalAsync(account, _siteService, _eligibility) == HeldCredentialsRefusal.None)
        {
            return user;
        }

        _logger.LogWarning("A password sign-in outside the sign-in page was refused, because the account's credentials are held until its email address is confirmed.");
        reportError?.Invoke(string.Empty, S["This account's password is paused until its owner confirms the email address. Sign in on the website to confirm it."]);

        return null;
    }

    /// <inheritdoc/>
    public Task<IUser> CreateUserAsync(IUser user, string password, Action<string, string> reportError)
        => _inner.CreateUserAsync(user, password, reportError);

    /// <inheritdoc/>
    public Task<bool> ChangeEmailAsync(IUser user, string newEmail, Action<string, string> reportError)
        => _inner.ChangeEmailAsync(user, newEmail, reportError);

    /// <inheritdoc/>
    public Task<bool> ChangePasswordAsync(IUser user, string currentPassword, string newPassword, Action<string, string> reportError)
        => _inner.ChangePasswordAsync(user, currentPassword, newPassword, reportError);

    /// <inheritdoc/>
    public Task<IUser> GetAuthenticatedUserAsync(ClaimsPrincipal principal)
        => _inner.GetAuthenticatedUserAsync(principal);

    /// <inheritdoc/>
    public Task<IUser> GetUserAsync(string usernameOrEmail)
        => _inner.GetUserAsync(usernameOrEmail);

    /// <inheritdoc/>
    public Task<IUser> GetUserByUniqueIdAsync(string userId)
        => _inner.GetUserByUniqueIdAsync(userId);

    /// <inheritdoc/>
    public Task<IUser> GetForgotPasswordUserAsync(string userId)
        => _inner.GetForgotPasswordUserAsync(userId);

    /// <inheritdoc/>
    public Task<bool> ResetPasswordAsync(string usernameOrEmail, string resetToken, string newPassword, Action<string, string> reportError)
        => _inner.ResetPasswordAsync(usernameOrEmail, resetToken, newPassword, reportError);

    /// <inheritdoc/>
    public Task<ClaimsPrincipal> CreatePrincipalAsync(IUser user)
        => _inner.CreatePrincipalAsync(user);

    /// <inheritdoc/>
    public Task<IUser> RegisterAsync(RegisterUserForm model, Action<string, string> reportError)
        => _inner.RegisterAsync(model, reportError);

    /// <inheritdoc/>
    public Task<bool> EnableAsync(IUser user)
        => _inner.EnableAsync(user);

    /// <inheritdoc/>
    public Task<bool> DisableAsync(IUser user)
        => _inner.DisableAsync(user);
}
