using CrestApps.OrchardCore.Users.Core.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using OrchardCore.Users.Events;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Users.Services;

/// <summary>
/// Ends the hold on an account's unproved credentials (<see cref="UserCredentialsProof.AreUnprovedCredentialsHeld"/>)
/// once its password is reset from a link Orchard Core e-mailed to its address: whoever followed the link controls the
/// mailbox, as a right code shows. The reset is recorded as the proof of the address, keeping the new password and, as
/// every first proof does (<see cref="EmailOwnershipProof"/>), removing the external logins and passkeys nobody proved
/// are the owner's, so whoever registered with the address can't sign back in through them once the hold ends. This is
/// how an account a code can no longer sign in to (one that gained a protected role, or on a site with local sign-in
/// off) gets its owner back in (review 4, Medium 4).
/// </summary>
public sealed class EmailOwnershipPasswordResetEvents : PasswordRecoveryFormEvents
{
    private readonly EmailOwnershipProof _proof;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger _logger;

    public EmailOwnershipPasswordResetEvents(
        EmailOwnershipProof proof,
        IHttpContextAccessor httpContextAccessor,
        ILogger<EmailOwnershipPasswordResetEvents> logger)
    {
        _proof = proof;
        _httpContextAccessor = httpContextAccessor;
        _logger = logger;
    }

    /// <inheritdoc/>
    public override async Task PasswordResetAsync(PasswordRecoveryContext context)
    {
        if (context?.User is not User account || !UserCredentialsProof.AreUnprovedCredentialsHeld(account))
        {
            return;
        }

        var result = await _proof.RecordAsync(account, passwordShown: true, shownLogin: null, _httpContextAccessor.HttpContext?.RequestAborted ?? CancellationToken.None);

        if (result == EmailProofResult.Failed)
        {
            _logger.LogWarning("The password of an account whose credentials were held was reset, but the proof of its email address could not be saved, so the hold stays.");
        }
    }
}
