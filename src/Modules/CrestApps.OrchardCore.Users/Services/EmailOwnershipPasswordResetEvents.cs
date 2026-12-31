using CrestApps.OrchardCore.Users.Core.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Users.Events;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Users.Services;

/// <summary>
/// Ends the hold on an account's unproved credentials (<see cref="UserCredentialsProof.AreUnprovedCredentialsHeld"/>)
/// once its password is reset from a link Orchard Core e-mailed to its address: whoever followed the link controls the
/// mailbox, as a right code shows. The reset is recorded as the proof of the address, keeping the new password and, as
/// every first proof does (<see cref="EmailOwnershipProof"/>), removing the external logins and passkeys nobody proved
/// are the owner's, so whoever registered with the address can't sign back in through them once the hold ends. This is
/// how an account a code can no longer sign in to, such as one that gained a protected role, gets its owner back in
/// (review 4, Medium 4). The page Orchard Core shows after the reset says only that the password was reset, so a notice on
/// it names what was removed (#1800). Where a normal visit to the login page doesn't show the password form, because local
/// sign-in is off or the page goes to the site's only external provider by itself, the owner is sent to an administrator
/// instead (<see cref="PasswordResetPage"/>). So is the owner of an account whose only second factor is a passkey
/// (<see cref="PasskeySecondFactor"/>): the account keeps it, and the hold stays until an administrator ends it.
/// <para>
/// Only a reset from that link counts. Orchard Core's admin <b>Edit Password</b> page raises
/// <see cref="PasswordResetAsync"/> too, and a password an administrator typed proves nothing about who reads the
/// address's mail: counting it would let whoever registered with the address ask support for a reset and come away with
/// the address proved, the owner's sign-ins ended and the owner's guest orders merged into their account. Orchard Core
/// raises <see cref="ResettingPasswordAsync"/> only from its anonymous reset page, before the token is checked, so that
/// request is marked there and the proof is recorded only for a reset the marked request made. An administrator's reset
/// leaves the hold in place; staff end it knowingly, from the user's page
/// (<see cref="Controllers.HeldCredentialsController"/>).
/// </para>
/// </summary>
public sealed class EmailOwnershipPasswordResetEvents : PasswordRecoveryFormEvents
{
    // The request Orchard Core's anonymous reset page (the e-mailed link) is handling, marked in ResettingPasswordAsync.
    private static readonly object _resetFromEmailedLinkKey = new();

    private readonly EmailOwnershipProof _proof;
    private readonly PasskeySecondFactor _passkeySecondFactor;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly INotifier _notifier;
    private readonly ILogger _logger;

    internal readonly IHtmlLocalizer H;

    public EmailOwnershipPasswordResetEvents(
        EmailOwnershipProof proof,
        PasskeySecondFactor passkeySecondFactor,
        IHttpContextAccessor httpContextAccessor,
        INotifier notifier,
        IHtmlLocalizer<EmailOwnershipPasswordResetEvents> htmlLocalizer,
        ILogger<EmailOwnershipPasswordResetEvents> logger)
    {
        _proof = proof;
        _passkeySecondFactor = passkeySecondFactor;
        _httpContextAccessor = httpContextAccessor;
        _notifier = notifier;
        H = htmlLocalizer;
        _logger = logger;
    }

    /// <inheritdoc/>
    public override Task ResettingPasswordAsync(Action<string, string> reportError)
    {
        // Raised only by the reset page the e-mailed link opens, never by the admin's Edit Password page.
        if (_httpContextAccessor.HttpContext is { } httpContext)
        {
            httpContext.Items[_resetFromEmailedLinkKey] = true;
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override async Task PasswordResetAsync(PasswordRecoveryContext context)
    {
        if (context?.User is not User account || !UserCredentialsProof.AreUnprovedCredentialsHeld(account))
        {
            return;
        }

        // A reset that didn't come through the e-mailed link, such as an administrator's, proves nothing about the mailbox.
        if (_httpContextAccessor.HttpContext?.Items.ContainsKey(_resetFromEmailedLinkKey) != true)
        {
            _logger.LogInformation("The password of an account whose credentials are held was reset other than from the e-mailed link, so the hold stays until the address's owner proves it.");

            return;
        }

        // The proof removes the passkeys, and an account that uses two-factor sign-in keeps its second factor.
        if (await _passkeySecondFactor.IsTheOnlyOneAsync(account))
        {
            _logger.LogInformation("The password of an account whose credentials are held was reset, and a passkey is its only second factor, so the hold stays until an administrator ends it.");

            return;
        }

        // The proof keeps the new password and removes every external login and passkey, so what goes is what is there now.
        var providers = EmailOwnershipProof.LoginProviderNames(account);
        var hasPasskeys = UserCredentialsProof.HasPasskeys(account);
        var result = await _proof.RecordAsync(account, passwordShown: true, shownLogin: null, _httpContextAccessor.HttpContext?.RequestAborted ?? CancellationToken.None);

        if (result == EmailProofResult.Failed)
        {
            _logger.LogWarning("The password of an account whose credentials were held was reset, but the proof of its email address could not be saved, so the hold stays.");

            return;
        }

        if (result != EmailProofResult.CredentialsRemoved)
        {
            return;
        }

        if (!string.IsNullOrEmpty(providers))
        {
            await _notifier.InformationAsync(H["Resetting the password removed this account's external logins ({0}), because they may not have been yours. You can link one again when you next log in with it, or later from your account's external logins.", providers]);
        }

        if (hasPasskeys)
        {
            await _notifier.InformationAsync(string.IsNullOrEmpty(providers)
                ? H["Resetting the password removed this account's passkeys, because they may not have been yours. Once you've logged in, you can add a passkey again from your account's security settings."]
                : H["This account's passkeys were removed too. You can add a passkey again from your account's security settings."]);
        }
    }
}
