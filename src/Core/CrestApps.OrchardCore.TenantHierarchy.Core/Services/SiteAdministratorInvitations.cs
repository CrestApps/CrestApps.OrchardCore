using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.TenantHierarchy.Core.Models;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;
using OrchardCore.Entities;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Roles;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using YesSql;

namespace CrestApps.OrchardCore.TenantHierarchy.Core.Services;

/// <summary>
/// Invites the first local administrator of this child tenant and lets them set a password. The account has no password until
/// then, and the link works once, for seven days, until a newer one replaces it.
/// </summary>
public sealed class SiteAdministratorInvitations
{
    /// <summary>
    /// How long a link works.
    /// </summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    private static readonly TimeSpan _lockWait = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(1);

    private readonly UserManager<IUser> _userManager;
    private readonly ISystemRoleProvider _systemRoles;
    private readonly ISession _session;
    private readonly IDistributedLock _distributedLock;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteAdministratorInvitations"/> class.
    /// </summary>
    /// <param name="userManager">The user manager.</param>
    /// <param name="systemRoles">Names the administrator role.</param>
    /// <param name="session">The session.</param>
    /// <param name="distributedLock">The distributed lock.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SiteAdministratorInvitations(
        UserManager<IUser> userManager,
        ISystemRoleProvider systemRoles,
        ISession session,
        IDistributedLock distributedLock,
        IClock clock,
        IStringLocalizer<SiteAdministratorInvitations> stringLocalizer)
    {
        _userManager = userManager;
        _systemRoles = systemRoles;
        _session = session;
        _distributedLock = distributedLock;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Makes an invitation. Earlier links stop working.
    /// </summary>
    /// <param name="userId">The account of an earlier invitation, or <see langword="null"/>.</param>
    /// <param name="email">The e-mail address.</param>
    /// <returns>The invitation, whose <see cref="ChildAdministratorInvitation.Url"/> is the token of the link.</returns>
    public async Task<ChildAdministratorInvitation> InviteAsync(string userId, string email)
    {
        if (!EmailAddresses.IsValid(email))
        {
            return Refused(S["Enter a valid e-mail address."]);
        }

        // Shared with the page that sets the password: an invitation saved over an account that is just being accepted would take its
        // password away.
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync($"SITE_ADMINISTRATOR_{userId}", _lockWait, _lockExpiration);

        if (!locked)
        {
            return Refused(S["The administrator is choosing a password right now. Try again in a moment."]);
        }

        await using (locker)
        {
            return await InviteLockedAsync(userId, email.Trim());
        }
    }

    /// <summary>
    /// Returns the person a link invites, or <see langword="null"/> when it doesn't work (any more).
    /// </summary>
    /// <param name="token">The token of the link.</param>
    public async Task<User> FindAsync(string token)
    {
        if (!TryRead(token, out var userId, out var secret) || await _userManager.FindByIdAsync(userId) is not User { IsEnabled: true } user)
        {
            return null;
        }

        var hash = DelegatedAccessTokens.Hash(secret);

        return user.TryGet<SiteAdministratorInvitation>(out var invitation) &&
            !string.IsNullOrEmpty(invitation.SecretHash) &&
            invitation.ExpiresUtc > _clock.UtcNow &&
            CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(invitation.SecretHash), Encoding.UTF8.GetBytes(hash)) &&
            !await _userManager.HasPasswordAsync(user)
                ? user
                : null;
    }

    /// <summary>
    /// Sets the password of the person a link invites. The link then no longer works.
    /// </summary>
    /// <param name="token">The token of the link.</param>
    /// <param name="password">The password.</param>
    public async Task<SiteAdministratorAcceptance> AcceptAsync(string token, string password)
    {
        if (!TryRead(token, out var userId, out _))
        {
            return new SiteAdministratorAcceptance(null, []);
        }

        var (locker, locked) = await _distributedLock.TryAcquireLockAsync($"SITE_ADMINISTRATOR_{userId}", _lockWait, _lockExpiration);

        if (!locked)
        {
            return new SiteAdministratorAcceptance(null, []);
        }

        await using (locker)
        {
            // Read only now, so of two requests with the same link the second one sees that it was used.
            if (await FindAsync(token) is not { } user)
            {
                return new SiteAdministratorAcceptance(null, []);
            }

            var result = await _userManager.AddPasswordAsync(user, password ?? string.Empty);

            if (!result.Succeeded)
            {
                return new SiteAdministratorAcceptance(user, [.. result.Errors.Select(error => error.Description)]);
            }

            // The link arrived at the address, so the address is theirs.
            user.EmailConfirmed = true;
            user.Put(new SiteAdministratorInvitation { AcceptedUtc = _clock.UtcNow });
            await _userManager.UpdateAsync(user);
            await _session.SaveChangesAsync();

            return new SiteAdministratorAcceptance(user, []);
        }
    }

    private async Task<ChildAdministratorInvitation> InviteLockedAsync(string userId, string email)
    {
        var invited = string.IsNullOrEmpty(userId) ? null : await _userManager.FindByIdAsync(userId) as User;

        if (invited is not null && await _userManager.HasPasswordAsync(invited))
        {
            return new ChildAdministratorInvitation { Result = TenantHierarchyResult.Success, UserId = invited.UserId, IsAccepted = true };
        }

        // An invitation the parent did not hear of, because the application stopped in between, is continued.
        var sameEmail = await _userManager.FindByEmailAsync(email) as User;
        invited ??= sameEmail is not null && sameEmail.TryGet<SiteAdministratorInvitation>(out _) && !await _userManager.HasPasswordAsync(sameEmail)
            ? sameEmail
            : null;

        if (sameEmail is not null && sameEmail.UserId != invited?.UserId)
        {
            return Refused(S["Someone with the e-mail address {0} already has an account in the site.", email]);
        }

        var isNew = invited is null;
        invited ??= new User { IsEnabled = true };

        if (!string.Equals(invited.Email, email, StringComparison.OrdinalIgnoreCase))
        {
            invited.Email = email;
            invited.EmailConfirmed = false;
            invited.UserName = await BuildUserNameAsync(email, invited.UserId);
        }

        var secret = DelegatedAccessTokens.CreateToken();
        var expiresUtc = _clock.UtcNow.Add(Lifetime);
        invited.Put(new SiteAdministratorInvitation { SecretHash = DelegatedAccessTokens.Hash(secret), ExpiresUtc = expiresUtc });

        var saved = isNew ? await _userManager.CreateAsync(invited) : await _userManager.UpdateAsync(invited);
        var role = _systemRoles.GetAdminRole().RoleName;

        if (saved.Succeeded && !await _userManager.IsInRoleAsync(invited, role))
        {
            saved = await _userManager.AddToRoleAsync(invited, role);
        }

        if (!saved.Succeeded)
        {
            await _session.CancelAsync();

            return Refused(string.Join(' ', saved.Errors.Select(error => error.Description)));
        }

        // Saved here, so a link that is sent always works.
        await _session.SaveChangesAsync();

        return new ChildAdministratorInvitation
        {
            Result = TenantHierarchyResult.Success,
            UserId = invited.UserId,
            Url = $"{invited.UserId}.{secret}",
            ExpiresUtc = expiresUtc,
        };
    }

    private async Task<string> BuildUserNameAsync(string email, string userId)
    {
        // The address is the name people remember. A site that doesn't allow all of its characters in a name gets what is before the @.
        var allowed = _userManager.Options.User.AllowedUserNameCharacters;
        var name = string.IsNullOrEmpty(allowed) || email.All(allowed.Contains)
            ? email
            : string.Concat(email[..email.LastIndexOf('@')].Where(allowed.Contains));

        for (var attempt = 1; ; attempt++)
        {
            var candidate = attempt == 1 && name.Length > 0 ? name : $"{name}{attempt}";

            if (await _userManager.FindByNameAsync(candidate) is not User taken || taken.UserId == userId)
            {
                return candidate;
            }
        }
    }

    private static bool TryRead(string token, out string userId, out string secret)
    {
        var separator = token?.IndexOf('.') ?? -1;
        var isToken = separator > 0 && separator < token.Length - 1 && token.Length <= 200;
        userId = isToken ? token[..separator] : null;
        secret = isToken ? token[(separator + 1)..] : null;

        return isToken;
    }

    private static ChildAdministratorInvitation Refused(string error)
        => new() { Result = TenantHierarchyResult.Failure(error) };
}
