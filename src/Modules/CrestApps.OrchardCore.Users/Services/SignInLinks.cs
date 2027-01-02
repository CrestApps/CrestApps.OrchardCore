using CrestApps.OrchardCore.Core.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using OrchardCore.Settings;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Users.Services;

/// <summary>
/// The default <see cref="ISignInLinks"/>.
/// </summary>
internal sealed class SignInLinks : ISignInLinks
{
    private const string EmailCodeRouteName = "EmailSignIn";
    private const string SignInRouteName = "Login";

    private readonly SiteUrlGenerator _urls;
    private readonly ISiteService _siteService;
    private readonly SignInManager<IUser> _signInManager;
    private readonly IOptionsMonitor<ExternalLoginOptions> _externalLoginOptions;

    /// <summary>
    /// Initializes a new instance of the <see cref="SignInLinks"/> class.
    /// </summary>
    /// <param name="urls">Makes the addresses.</param>
    /// <param name="siteService">The site's settings.</param>
    /// <param name="signInManager">The sign-in manager, which knows the site's external providers.</param>
    /// <param name="externalLoginOptions">Whether the login page goes to the only external provider by itself.</param>
    public SignInLinks(
        SiteUrlGenerator urls,
        ISiteService siteService,
        SignInManager<IUser> signInManager,
        IOptionsMonitor<ExternalLoginOptions> externalLoginOptions)
    {
        _urls = urls;
        _siteService = siteService;
        _signInManager = signInManager;
        _externalLoginOptions = externalLoginOptions;
    }

    /// <inheritdoc/>
    public Task<string> GetSignInUrlAsync(CancellationToken cancellationToken = default)
        => _urls.GetSiteUrlAsync(SignInRouteName, new { area = OrchardCoreFeatureIds.Users });

    /// <inheritdoc/>
    public async Task<string> GetPasswordResetUrlAsync(CancellationToken cancellationToken = default)
        => await PasswordResetPage.LetsPeopleInAsync(_siteService, _signInManager, _externalLoginOptions.CurrentValue)
            ? await _urls.GetSiteUrlAsync(PasswordResetPage.RouteName, new { area = OrchardCoreFeatureIds.Users })
            : null;

    /// <inheritdoc/>
    public async Task<string> GetEmailCodeUrlAsync(CancellationToken cancellationToken = default)
        => await EmailSignInAvailability.IsAvailableAsync(_siteService)
            ? await _urls.GetSiteUrlAsync(EmailCodeRouteName, new { area = UsersConstants.Feature.Area })
            : null;
}
