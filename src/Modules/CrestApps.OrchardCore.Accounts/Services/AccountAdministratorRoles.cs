using CrestApps.OrchardCore.Accounts.Indexes;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.Security;
using OrchardCore.Users;
using YesSql;

namespace CrestApps.OrchardCore.Accounts.Services;

/// <summary>
/// Keeps the role of <see cref="AccountMembersOptions.AdministratorRoleName"/> on the admins of the published accounts:
/// a user is put in it, through <see cref="IRoleGrantService"/> with the account as the grant, while they are the admin
/// of an account, and taken out when no account makes them one. Whatever changes the members (the user editor's Account
/// Membership card, an accepted invitation, the members page, a recipe, an import, an AI tool) saves the account, and the
/// members part handler then calls <see cref="SyncAsync"/> for everyone the change may touch.
/// </summary>
internal sealed class AccountAdministratorRoles
{
    private readonly ISession _session;
    private readonly IRoleGrantService _roleGrantService;
    private readonly RoleManager<IRole> _roleManager;
    private readonly UserManager<IUser> _userManager;
    private readonly IOptions<AccountMembersOptions> _options;
    private readonly ILogger _logger;
    private bool? _roleExists;

    public AccountAdministratorRoles(
        ISession session,
        IRoleGrantService roleGrantService,
        RoleManager<IRole> roleManager,
        UserManager<IUser> userManager,
        IOptions<AccountMembersOptions> options,
        ILogger<AccountAdministratorRoles> logger)
    {
        _session = session;
        _roleGrantService = roleGrantService;
        _roleManager = roleManager;
        _userManager = userManager;
        _options = options;
        _logger = logger;
    }

    /// <summary>
    /// Gets the role, or <see langword="null"/> when account admins are put in no role.
    /// </summary>
    public string RoleName
        => string.IsNullOrWhiteSpace(_options.Value.AdministratorRoleName) ? null : _options.Value.AdministratorRoleName.Trim();

    /// <summary>
    /// Puts a user in the role for each published account they are the admin of, and takes back the grant of each
    /// account that no longer makes them one; the user leaves the role when no grant is left and a grant put them in it.
    /// </summary>
    /// <param name="userId">The user id.</param>
    /// <returns>A task.</returns>
    public async Task SyncAsync(string userId)
    {
        if (RoleName is not { } roleName || string.IsNullOrEmpty(userId))
        {
            return;
        }

        var accounts = await _session
            .Query<ContentItem, AccountMemberIndex>(index => index.UserId == userId && index.Published)
            .ListAsync();

        var adminOf = accounts
            .Where(account => account.Published &&
                account.TryGet<AccountMembersPart>(out var part) &&
                part.FindMember(userId)?.Role == AccountMemberRole.Admin)
            .Select(account => account.ContentItemId)
            .ToHashSet(StringComparer.Ordinal);

        var granted = (await _roleGrantService.ListAsync(userId))
            .Where(grant => string.Equals(grant.Source, AccountsConstants.AdministratorRoleGrantSource, StringComparison.Ordinal) &&
                string.Equals(grant.RoleName, roleName, StringComparison.OrdinalIgnoreCase))
            .Select(grant => grant.SourceId)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var accountId in granted.Where(accountId => !adminOf.Contains(accountId)))
        {
            await _roleGrantService.RevokeAsync(userId, roleName, AccountsConstants.AdministratorRoleGrantSource, accountId);
        }

        var missing = adminOf.Where(accountId => !granted.Contains(accountId)).ToList();

        // A grant that is recorded while the user is out of the role (someone took it away on the user editor) is made
        // again, which puts them back in it.
        if (missing.Count == 0 && adminOf.Count > 0 && await _userManager.FindByIdAsync(userId) is { } user && !await _userManager.IsInRoleAsync(user, roleName))
        {
            missing.Add(adminOf.First());
        }

        if (missing.Count == 0 || !await RoleExistsAsync(roleName))
        {
            return;
        }

        foreach (var accountId in missing)
        {
            await _roleGrantService.GrantAsync(userId, roleName, AccountsConstants.AdministratorRoleGrantSource, accountId);
        }
    }

    // The role is named in the configuration, not made here: a missing one is logged and nobody is put in it.
    private async Task<bool> RoleExistsAsync(string roleName)
    {
        _roleExists ??= await _roleManager.FindByNameAsync(_roleManager.NormalizeKey(roleName)) is not null;

        if (_roleExists == false && _logger.IsEnabled(LogLevel.Warning))
        {
            _logger.LogWarning("Account admins are not put in the '{RoleName}' role because the role does not exist.", roleName);
        }

        return _roleExists.Value;
    }
}
