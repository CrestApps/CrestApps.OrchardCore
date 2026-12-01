using System.Text.Encodings.Web;
using System.Text.Json;
using CrestApps.OrchardCore.Commerce.Emails;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Customers.Core.Services;
using CrestApps.OrchardCore.Throttling;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Users.Core.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Customers.Services;

/// <summary>
/// The guest-order claim link (SEC-C3). A signed-in user whose address isn't proved asks for it; it is e-mailed to the
/// account's address, signed for <see cref="GuestOrderClaimConstants.TokenPurpose"/>; and following it, signed
/// in as the same user with the address unchanged, proves the address and merges the guest customers that bought with it
/// into the user's customer through <see cref="ICustomerMergeService"/>. It is for any store, whatever its e-mail
/// validation and sign-in settings, and for users who confirmed their address before the marker existed.
/// </summary>
/// <remarks>
/// <para>
/// The link names the account, its address and its security stamp, and works for a day. A link for another account, for
/// an address the account no longer has, or sent before the stamp last changed is refused. The proof rotates the stamp,
/// so a link that was used never works again.
/// </para>
/// <para>
/// The link proves who reads the mail, not whose the account's other credentials are: someone may have registered with
/// the address and linked a login of their own. So the proof goes through <see cref="IEmailOwnershipRecorder"/>, by the
/// same rules as the "Confirm it's you" pages: the password typed on the claim page is kept, the external logins and
/// passkeys nobody proved are removed, and every earlier sign-in ends. An account without a password that signs in
/// through an external login is sent to the "Confirm it's you" page, where it can keep that login.
/// </para>
/// </remarks>
public sealed class GuestOrderClaims
{
    /// <summary>
    /// How long a link works.
    /// </summary>
    public static readonly TimeSpan LinkLifetime = TimeSpan.FromDays(1);

    private readonly SignedTokenService _signedTokens;
    private readonly UserManager<IUser> _userManager;
    private readonly IEmailOwnershipRecorder _recorder;
    private readonly ICustomerMergeService _mergeService;
    private readonly ICustomerStore _customerStore;
    private readonly IAttemptLimiter _limiter;
    private readonly ICommerceEmailSender _emailSender;
    private readonly SiteUrlGenerator _siteUrls;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    public GuestOrderClaims(
        SignedTokenService signedTokens,
        UserManager<IUser> userManager,
        IEmailOwnershipRecorder recorder,
        ICustomerMergeService mergeService,
        ICustomerStore customerStore,
        IAttemptLimiter limiter,
        ICommerceEmailSender emailSender,
        SiteUrlGenerator siteUrls,
        ILogger<GuestOrderClaims> logger,
        IStringLocalizer<GuestOrderClaims> stringLocalizer)
    {
        _signedTokens = signedTokens;
        _userManager = userManager;
        _recorder = recorder;
        _mergeService = mergeService;
        _customerStore = customerStore;
        _limiter = limiter;
        _emailSender = emailSender;
        _siteUrls = siteUrls;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <summary>
    /// Whether the user can ask for a link: they have an address and it isn't proved yet.
    /// </summary>
    /// <param name="account">The signed-in user.</param>
    public static bool CanRequest(User account)
        => account is { Email.Length: > 0 } && !UserEmailOwnership.IsVerified(account.Properties, account.Email);

    /// <summary>
    /// Whether the account must confirm on the "Confirm it's you" page instead: it has no password to type, but signs in
    /// through an external login or a passkey, which following a link would remove.
    /// </summary>
    /// <param name="account">The signed-in user.</param>
    public static bool NeedsConfirmationPage(User account)
        => account is not null && string.IsNullOrEmpty(account.PasswordHash) && UserCredentialsProof.HasCredentials(account);

    /// <summary>
    /// Whether the claim page asks for the account's password, which the proof then keeps.
    /// </summary>
    /// <param name="account">The signed-in user.</param>
    public static bool AsksPassword(User account)
        => !string.IsNullOrEmpty(account?.PasswordHash);

    /// <summary>
    /// Returns the token of a link for <paramref name="account"/> as it is now.
    /// </summary>
    /// <param name="account">The account the link is for.</param>
    public string CreateToken(User account)
    {
        ArgumentNullException.ThrowIfNull(account);

        var payload = JsonSerializer.Serialize(new ClaimToken(account.UserId, NormalizeAddress(account.Email), account.SecurityStamp));

        return _signedTokens.Protect(GuestOrderClaimConstants.TokenPurpose, payload, LinkLifetime);
    }

    /// <summary>
    /// Whether <paramref name="token"/> is a link for <paramref name="account"/> as it is now: the same account, address
    /// and security stamp, and still within its lifetime.
    /// </summary>
    /// <param name="token">The token, as the link carried it.</param>
    /// <param name="account">The signed-in user.</param>
    public bool IsFor(string token, User account)
    {
        if (string.IsNullOrEmpty(token) || account is null || string.IsNullOrEmpty(account.SecurityStamp) || NormalizeAddress(account.Email) is not { } email)
        {
            return false;
        }

        try
        {
            return _signedTokens.Unprotect(GuestOrderClaimConstants.TokenPurpose, token) is { } payload &&
                JsonSerializer.Deserialize<ClaimToken>(payload) is { } read &&
                string.Equals(read.UserId, account.UserId, StringComparison.Ordinal) &&
                string.Equals(read.Email, email, StringComparison.Ordinal) &&
                string.Equals(read.SecurityStamp, account.SecurityStamp, StringComparison.Ordinal);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// E-mails a link to the account's address, when guest customers bought with it. The answer is the same whether or
    /// not they did. Each request counts toward the user's limit and the network's.
    /// </summary>
    /// <param name="account">The signed-in user.</param>
    /// <param name="networkKey">The key of the network the request came from.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<GuestOrderClaimRequestResult> RequestAsync(User account, string networkKey, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(account);

        if (!CanRequest(account))
        {
            return GuestOrderClaimRequestResult.AlreadyConfirmed;
        }

        if (!_emailSender.CanSend)
        {
            return GuestOrderClaimRequestResult.EmailUnavailable;
        }

        if (!(await _limiter.AcquireAsync(GuestOrderClaimConstants.NetworkAttemptPolicy, networkKey ?? string.Empty, cancellationToken)).Allowed ||
            !(await _limiter.AcquireAsync(GuestOrderClaimConstants.UserAttemptPolicy, account.UserId, cancellationToken)).Allowed)
        {
            return GuestOrderClaimRequestResult.TooManyRequests;
        }

        if ((await _customerStore.ListGuestsByEmailAsync(account.Email, cancellationToken)).Count == 0)
        {
            return GuestOrderClaimRequestResult.Requested;
        }

        var url = await _siteUrls.GetUrlAsync(GuestOrderClaimConstants.ConfirmRouteName, new { token = CreateToken(account) });

        if (string.IsNullOrEmpty(url))
        {
            _logger.LogWarning("The guest-order claim link could not be built, so it was not sent.");

            return GuestOrderClaimRequestResult.Requested;
        }

        await _emailSender.SendAsync(new CommerceEmail
        {
            Kind = GuestOrderClaimConstants.EmailKind,
            To = account.Email,
            Reference = "Guest order claim",
        }, _ =>
        {
            var encoder = HtmlEncoder.Default;
            var subject = S["Add your guest orders to your account"].Value;
            var text = S["Someone signed in to an account on our store asked to add the orders placed as a guest with this email address to the account. If that was you, open the link below while signed in to that account. It works for a day. If it wasn't you, ignore this email: nothing changes."].Value;

            return Task.FromResult(new CommerceEmailContent
            {
                Subject = subject,
                Text = text + Environment.NewLine + Environment.NewLine + url,
                Html = "<p>" + encoder.Encode(text) + "</p><p><a href=\"" + encoder.Encode(url) + "\">" + encoder.Encode(S["Add my guest orders"].Value) + "</a></p>",
                Values = new Dictionary<string, string> { ["Url"] = url },
            });
        }, cancellationToken);

        return GuestOrderClaimRequestResult.Requested;
    }

    /// <summary>
    /// Follows a link: when it is for the signed-in user as they are now and the password typed is theirs (for an
    /// account that has one), records the address as proved and merges the guest customers that bought with it.
    /// </summary>
    /// <param name="account">The signed-in user.</param>
    /// <param name="token">The token, as the link carried it.</param>
    /// <param name="password">The password typed on the claim page, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<GuestOrderClaimResult> ClaimAsync(User account, string token, string password, CancellationToken cancellationToken = default)
    {
        if (account is null || string.IsNullOrWhiteSpace(account.Email))
        {
            return GuestOrderClaimResult.InvalidLink;
        }

        if (UserEmailOwnership.IsVerified(account.Properties, account.Email))
        {
            return GuestOrderClaimResult.AlreadyConfirmed;
        }

        if (!IsFor(token, account))
        {
            return GuestOrderClaimResult.InvalidLink;
        }

        if (NeedsConfirmationPage(account))
        {
            return GuestOrderClaimResult.UseConfirmationPage;
        }

        var passwordShown = AsksPassword(account);

        if (passwordShown)
        {
            if (string.IsNullOrEmpty(password))
            {
                return GuestOrderClaimResult.PasswordRequired;
            }

            // A locked-out account is refused like a wrong password, and a wrong one counts toward the lockout.
            if (await _userManager.IsLockedOutAsync(account) || !await _userManager.CheckPasswordAsync(account, password))
            {
                await _userManager.AccessFailedAsync(account);

                return GuestOrderClaimResult.WrongPassword;
            }
        }

        if (await _recorder.RecordAsync(account, passwordShown, cancellationToken) == EmailProofResult.Failed)
        {
            return GuestOrderClaimResult.Failed;
        }

        try
        {
            var merged = await _mergeService.MergeVerifiedGuestsAsync(account.UserId, cancellationToken);

            if (merged > 0 && _logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation("A claim link merged {Count} guest customers into the customer of a user.", merged);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The address is proved, so the merge runs again at the next sign-in.
            _logger.LogError(exception, "The guest customers of a user who followed a claim link could not be merged; they merge on the next sign-in.");
        }

        return GuestOrderClaimResult.Claimed;
    }

    // Compared as Orchard Core normalizes an address for its lookup, but exactly.
    private static string NormalizeAddress(string email)
        => string.IsNullOrWhiteSpace(email) ? null : email.Trim().Normalize().ToUpperInvariant();

    private sealed record ClaimToken(string UserId, string Email, string SecurityStamp);
}
