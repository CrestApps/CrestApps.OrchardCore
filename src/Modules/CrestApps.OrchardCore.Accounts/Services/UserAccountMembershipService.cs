using CrestApps.OrchardCore.Accounts.Models;
using OrchardCore.ContentManagement;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Accounts.Services;

/// <summary>
/// The account a user belongs to, as the Account Membership card of the user editor reads and changes it. The membership
/// is kept where it always is, in the account's <see cref="AccountMembersPart"/>, so the member index, the contact link
/// and every module that reads an account's members see the change. A user is a member of one account at most:
/// choosing another account moves them, and choosing none takes them out.
/// </summary>
internal sealed class UserAccountMembershipService
{
    private readonly IAccountMemberService _accountMemberService;
    private readonly IContentManager _contentManager;

    // The changes the user editor asked for, kept until the user is saved, so a form that fails validation changes
    // nothing. Keyed by the user being saved, which Orchard Core passes on to the user events.
    private readonly Dictionary<IUser, UserAccountMembershipChange> _pending = new(ReferenceEqualityComparer.Instance);

    public UserAccountMembershipService(IAccountMemberService accountMemberService, IContentManager contentManager)
    {
        _accountMemberService = accountMemberService;
        _contentManager = contentManager;
    }

    /// <summary>
    /// Returns the latest version of the account the user belongs to and the user's member entry, or <see langword="null"/>.
    /// </summary>
    /// <param name="userId">The user id.</param>
    public async Task<UserAccountMembership> GetAsync(string userId)
    {
        if (string.IsNullOrEmpty(userId))
        {
            return null;
        }

        var accountId = await _accountMemberService.FindOtherAccountIdAsync(userId, null)
            ?? (await _accountMemberService.FindAccountAsync(userId))?.ContentItemId;

        if (string.IsNullOrEmpty(accountId))
        {
            return null;
        }

        var latest = await _contentManager.GetAsync(accountId, VersionOptions.Latest);
        var member = FindMember(latest, userId);

        if (member is null)
        {
            var published = await _contentManager.GetAsync(accountId, VersionOptions.Published);

            member = FindMember(published, userId);
            latest ??= published;
        }

        return latest is null || member is null ? null : new UserAccountMembership(latest, member);
    }

    /// <summary>
    /// Returns the latest version of an account that has members, or <see langword="null"/> when there is no such
    /// account.
    /// </summary>
    /// <param name="accountId">The account's content item id.</param>
    public async Task<ContentItem> FindAccountAsync(string accountId)
    {
        if (string.IsNullOrWhiteSpace(accountId))
        {
            return null;
        }

        var account = await _contentManager.GetAsync(accountId.Trim(), VersionOptions.Latest);

        return account is not null && account.Has<AccountMembersPart>() ? account : null;
    }

    /// <summary>
    /// Keeps a change for a user until the user is saved; <see cref="ApplyPendingAsync"/> then makes it.
    /// </summary>
    /// <param name="user">The user being saved.</param>
    /// <param name="accountId">The account to put the user in, or <see langword="null"/> to take them out of their account.</param>
    /// <param name="role">The user's role in the account.</param>
    public void SetPending(IUser user, string accountId, AccountMemberRole role)
    {
        ArgumentNullException.ThrowIfNull(user);

        _pending[user] = new UserAccountMembershipChange(string.IsNullOrWhiteSpace(accountId) ? null : accountId.Trim(), role);
    }

    /// <summary>
    /// Makes the change kept for a user, if any, now that the user is saved.
    /// </summary>
    /// <param name="user">The saved user.</param>
    /// <param name="userId">The user id.</param>
    /// <param name="userName">The user name.</param>
    /// <param name="email">The email.</param>
    /// <returns><see langword="true"/> when a change was kept and made.</returns>
    public async Task<bool> ApplyPendingAsync(IUser user, string userId, string userName, string email)
    {
        if (user is null || !_pending.Remove(user, out var change))
        {
            return false;
        }

        return await SetAsync(userId, userName, email, change.AccountId, change.Role);
    }

    /// <summary>
    /// Puts a user in an account with a role, taking them out of any other account, or takes them out of their account.
    /// Both the published version of an account and its draft are changed, so publishing the draft later keeps the change.
    /// </summary>
    /// <param name="userId">The user id.</param>
    /// <param name="userName">The user name, kept on the member.</param>
    /// <param name="email">The email, kept on the member and matched to the account's contacts.</param>
    /// <param name="accountId">The account, or <see langword="null"/> to take the user out of their account.</param>
    /// <param name="role">The user's role in the account.</param>
    /// <returns><see langword="false"/> when the account isn't found or has no members.</returns>
    public async Task<bool> SetAsync(string userId, string userName, string email, string accountId, AccountMemberRole role)
    {
        ArgumentException.ThrowIfNullOrEmpty(userId);

        accountId = string.IsNullOrWhiteSpace(accountId) ? null : accountId.Trim();

        if (accountId is not null && await FindAccountAsync(accountId) is null)
        {
            return false;
        }

        await RemoveFromOtherAccountsAsync(userId, accountId);

        if (accountId is null)
        {
            return true;
        }

        await ChangeAsync(accountId, part =>
        {
            var member = part.FindMember(userId);

            if (member is null)
            {
                part.Members.Add(new AccountMember
                {
                    UserId = userId,
                    UserName = userName,
                    Email = email,
                    Role = role,
                });

                return true;
            }

            if (member.Role == role &&
                string.Equals(member.UserName, userName, StringComparison.Ordinal) &&
                string.Equals(member.Email, email, StringComparison.Ordinal))
            {
                return false;
            }

            member.Role = role;
            member.UserName = userName;
            member.Email = email;

            return true;
        });

        return true;
    }

    // Takes the user out of every account other than the one given, in a draft or published. A user is in one account
    // at most, but an account saved before the rule, or by a recipe, may break it, so each one found is changed.
    private async Task RemoveFromOtherAccountsAsync(string userId, string exceptAccountId)
    {
        var done = new HashSet<string>(StringComparer.Ordinal);

        while (await _accountMemberService.FindOtherAccountIdAsync(userId, exceptAccountId) is { Length: > 0 } otherId && done.Add(otherId))
        {
            await ChangeAsync(otherId, part => part.Members.RemoveAll(member => member?.UserId == userId) > 0);
        }

        // A draft that already dropped the user leaves them in the published account only.
        if ((await _accountMemberService.FindAccountAsync(userId))?.ContentItemId is { Length: > 0 } publishedId &&
            !string.Equals(publishedId, exceptAccountId, StringComparison.Ordinal) &&
            done.Add(publishedId))
        {
            await ChangeAsync(publishedId, part => part.Members.RemoveAll(member => member?.UserId == userId) > 0);
        }
    }

    private async Task ChangeAsync(string accountId, Func<AccountMembersPart, bool> change)
    {
        var published = await _contentManager.GetAsync(accountId, VersionOptions.Published);
        var latest = await _contentManager.GetAsync(accountId, VersionOptions.Latest);

        foreach (var version in new[] { published, latest }.Where(item => item is not null).DistinctBy(item => item.ContentItemVersionId))
        {
            if (!version.TryGet<AccountMembersPart>(out var part))
            {
                continue;
            }

            part.Members ??= [];

            if (!change(part))
            {
                continue;
            }

            version.Apply(part);

            // Saving runs the members part handler, which links the member to the account's contact with their email.
            await _contentManager.UpdateAsync(version);
        }
    }

    private static AccountMember FindMember(ContentItem account, string userId)
        => account is not null && account.TryGet<AccountMembersPart>(out var part) ? part.FindMember(userId) : null;
}

/// <summary>
/// The account a user belongs to.
/// </summary>
/// <param name="Account">The latest version of the account.</param>
/// <param name="Member">The user's member entry.</param>
internal sealed record UserAccountMembership(ContentItem Account, AccountMember Member);

/// <summary>
/// A change of a user's account the user editor asked for.
/// </summary>
/// <param name="AccountId">The account, or <see langword="null"/> for none.</param>
/// <param name="Role">The role in the account.</param>
internal sealed record UserAccountMembershipChange(string AccountId, AccountMemberRole Role);
