using System.Security.Claims;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Accounts.ViewModels;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Accounts.Services;

/// <summary>
/// What the members page of a signed-in user's own account does, on the storefront account and through the AI tools:
/// every member sees who the account's members are, and an account admin also sees the invitations still waiting,
/// invites a person by e-mail and takes an invitation back. It always works on the account the user is a member of and
/// never takes an account id, so nobody reaches another account through it.
/// </summary>
public sealed class AccountMemberPages
{
    private readonly IAccountMemberService _members;
    private readonly IAccountInvitationService _invitations;

    /// <summary>
    /// Initializes a new instance of the <see cref="AccountMemberPages"/> class.
    /// </summary>
    /// <param name="members">The service that finds the account a user is a member of.</param>
    /// <param name="invitations">The invitation service.</param>
    public AccountMemberPages(IAccountMemberService members, IAccountInvitationService invitations)
    {
        _members = members;
        _invitations = invitations;
    }

    /// <summary>
    /// Builds the members page of the user's account: its members, and for an account admin the invitations still
    /// waiting.
    /// </summary>
    /// <param name="user">The signed-in user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page, or <see langword="null"/> when the user is a member of no account.</returns>
    public async Task<AccountMembersViewModel> BuildAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        var membership = await _members.FindMembershipAsync(user, cancellationToken);

        if (membership is null)
        {
            return null;
        }

        return new AccountMembersViewModel
        {
            AccountName = membership.Account.DisplayText,
            IsAdmin = membership.IsAdmin,
            Members = membership.Account.TryGet<AccountMembersPart>(out var part) ? part.Members ?? [] : [],
            Invitations = membership.IsAdmin
                ? (await _invitations.ListForAccountAsync(membership.Account.ContentItemId, cancellationToken)).Where(invitation => invitation.State == AccountInvitationState.Pending).ToArray()
                : [],
        };
    }

    /// <summary>
    /// Invites a person to the account the user manages. The invitation service e-mails the link; its token is never
    /// handed back to the caller.
    /// </summary>
    /// <param name="user">The signed-in user, who must be an admin of their account.</param>
    /// <param name="email">The e-mail address to invite.</param>
    /// <param name="role">The role the person gets.</param>
    /// <param name="message">A short message from the user, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// The invitation, or why it was not sent, without the link's token; <see langword="null"/> when the user is not an
    /// account admin.
    /// </returns>
    public async Task<AccountInvitationResult> InviteAsync(ClaimsPrincipal user, string email, AccountMemberRole role, string message, CancellationToken cancellationToken = default)
    {
        var membership = await _members.FindMembershipAsync(user, cancellationToken);

        if (membership is not { IsAdmin: true })
        {
            return null;
        }

        var result = await _invitations.InviteAsync(new AccountInvitationRequest
        {
            AccountId = membership.Account.ContentItemId,
            Email = email,
            Role = Enum.IsDefined(role) ? role : AccountMemberRole.Member,
            Message = message,
            InvitedBy = user.Identity?.Name,
        }, cancellationToken);

        // The link is e-mailed to the person invited and only to them.
        return new AccountInvitationResult
        {
            Invitation = result.Invitation,
            Error = result.Error,
        };
    }

    /// <summary>
    /// Takes back an invitation to the account the user manages.
    /// </summary>
    /// <param name="user">The signed-in user, who must be an admin of their account.</param>
    /// <param name="invitationId">The invitation's id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How it went, and the invitation when it is one of the account's.</returns>
    public async Task<(AccountInvitationRevokeResult Result, AccountInvitation Invitation)> RevokeAsync(ClaimsPrincipal user, string invitationId, CancellationToken cancellationToken = default)
    {
        var membership = await _members.FindMembershipAsync(user, cancellationToken);
        var invitation = string.IsNullOrEmpty(invitationId) ? null : await _invitations.FindByIdAsync(invitationId, cancellationToken);

        // An invitation of another account answers as one that does not exist.
        if (membership is not { IsAdmin: true } || invitation?.AccountId != membership.Account.ContentItemId)
        {
            return (membership is { IsAdmin: true } ? AccountInvitationRevokeResult.NotFound : AccountInvitationRevokeResult.NotAllowed, null);
        }

        return await _invitations.RevokeAsync(invitationId, user.Identity?.Name, cancellationToken) is { } revoked
            ? (AccountInvitationRevokeResult.Revoked, revoked)
            : (AccountInvitationRevokeResult.AlreadyClosed, invitation);
    }
}

/// <summary>
/// How taking an invitation back went.
/// </summary>
public enum AccountInvitationRevokeResult
{
    /// <summary>
    /// The invitation was taken back.
    /// </summary>
    Revoked,

    /// <summary>
    /// The invitation was already accepted, taken back or expired.
    /// </summary>
    AlreadyClosed,

    /// <summary>
    /// The account the user manages has no such invitation.
    /// </summary>
    NotFound,

    /// <summary>
    /// The user is not an admin of an account.
    /// </summary>
    NotAllowed,
}
