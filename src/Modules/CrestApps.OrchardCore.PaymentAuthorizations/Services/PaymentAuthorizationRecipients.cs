using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Services;

/// <summary>
/// Finds who is told of an authorization: the person who signed, and the payer's billing contact and the people who manage
/// its billing, so a payer hears of an authorization someone else signed in its name.
/// </summary>
internal sealed class PaymentAuthorizationRecipients
{
    private const int MaxMembers = 50;

    private readonly UserManager<IUser> _users;
    private readonly IUserClaimsPrincipalFactory<IUser> _principals;
    private readonly IAuthorizationService _authorizationService;
    private readonly IPartyMembershipService _membership;
    private readonly IPartyBillingProfileService _profiles;

    public PaymentAuthorizationRecipients(
        UserManager<IUser> users,
        IUserClaimsPrincipalFactory<IUser> principals,
        IAuthorizationService authorizationService,
        IPartyMembershipService membership,
        IPartyBillingProfileService profiles)
    {
        _users = users;
        _principals = principals;
        _authorizationService = authorizationService;
        _membership = membership;
        _profiles = profiles;
    }

    /// <summary>
    /// Gets the person who signs.
    /// </summary>
    /// <param name="authorization">The authorization.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The person.</returns>
    public async Task<PaymentAuthorizationRecipient> GetSignerAsync(PaymentAuthorization authorization, CancellationToken cancellationToken)
    {
        var user = await FindUserAsync(authorization.SignerUserId);

        // Whoever asked may have left the address out because the signer has an account.
        var email = string.IsNullOrWhiteSpace(authorization.SignerEmail) && user is not null
            ? await _users.GetEmailAsync(user)
            : authorization.SignerEmail;

        return new PaymentAuthorizationRecipient(
            authorization.SignerUserId,
            email,
            user is not null && await CanOpenAsync(authorization, user, cancellationToken));
    }

    /// <summary>
    /// Gets the payer's billing contact and the people who manage its billing, without the person who signed. Each address
    /// is there once.
    /// </summary>
    /// <param name="authorization">The authorization.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The people.</returns>
    public async Task<IReadOnlyList<PaymentAuthorizationRecipient>> GetPayerContactsAsync(PaymentAuthorization authorization, CancellationToken cancellationToken)
    {
        var recipients = new List<PaymentAuthorizationRecipient>();
        var addresses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(authorization.SignerEmail))
        {
            addresses.Add(authorization.SignerEmail.Trim());
        }

        if (await FindUserAsync(authorization.SignerUserId) is { } signer && await _users.GetEmailAsync(signer) is { Length: > 0 } signerEmail)
        {
            addresses.Add(signerEmail);
        }

        var members = await _membership.GetMemberUserIdsAsync(authorization.Payer, PartyAccess.Billing, cancellationToken);

        foreach (var userId in members.Where(userId => !string.Equals(userId, authorization.SignerUserId, StringComparison.Ordinal)).Take(MaxMembers))
        {
            if (await FindUserAsync(userId) is not { } user)
            {
                continue;
            }

            var email = await _users.GetEmailAsync(user);

            if (string.IsNullOrWhiteSpace(email) || addresses.Add(email.Trim()))
            {
                recipients.Add(new PaymentAuthorizationRecipient(userId, email, await CanOpenAsync(authorization, user, cancellationToken)));
            }
        }

        if ((await _profiles.GetAsync(authorization.Payer, cancellationToken))?.Contact?.Email is { } contact
            && !string.IsNullOrWhiteSpace(contact)
            && addresses.Add(contact.Trim()))
        {
            recipients.Add(new PaymentAuthorizationRecipient(null, contact.Trim(), CanOpen: false));
        }

        return recipients;
    }

    private async Task<IUser> FindUserAsync(string userId)
        => string.IsNullOrEmpty(userId) ? null : await _users.FindByIdAsync(userId);

    // The same two rules as the page itself.
    private async Task<bool> CanOpenAsync(PaymentAuthorization authorization, IUser user, CancellationToken cancellationToken)
        => await _membership.IsMemberAsync(authorization.Payer, await _users.GetUserIdAsync(user), PartyAccess.Billing, cancellationToken)
            && await _authorizationService.AuthorizeAsync(await _principals.CreateAsync(user), PaymentAuthorizationsPermissions.ManageOwnPaymentAuthorizations);
}
