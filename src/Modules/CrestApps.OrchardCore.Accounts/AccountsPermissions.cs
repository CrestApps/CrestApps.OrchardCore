using OrchardCore;
using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Accounts;

/// <summary>
/// The permissions of the Accounts features.
/// </summary>
public static class AccountsPermissions
{
    /// <summary>
    /// Chooses the users who sign in for an account and what each of them may do for it.
    /// </summary>
    public static readonly Permission ManageAccountMembers = new(
        "ManageAccountMembers",
        LocalizationSource.Create("Manage the users who sign in for accounts", typeof(AccountsPermissions)));

    /// <summary>
    /// Chooses the staff who look after an account: its owner and its account team. Being on the team opens the account's
    /// records to the "my accounts" permissions (its agreements and invoices), so changing it is security critical and
    /// editing the account does not include it.
    /// </summary>
    public static readonly Permission ManageAccountTeams = new(
        "ManageAccountTeams",
        LocalizationSource.Create("Choose the owner and team of accounts", typeof(AccountsPermissions)),
        isSecurityCritical: true);

    /// <summary>
    /// Changes the account settings under Settings > Accounts, such as the weights of the account health signals.
    /// </summary>
    public static readonly Permission ManageAccountSettings = new(
        "ManageAccountSettings",
        LocalizationSource.Create("Manage account settings, such as the weights of account health", typeof(AccountsPermissions)));
}

/// <summary>
/// Provides the permission of Settings > Accounts.
/// </summary>
internal sealed class AccountsPermissionProvider : IPermissionProvider
{
    private readonly IEnumerable<Permission> _allPermissions =
    [
        AccountsPermissions.ManageAccountSettings,
    ];

    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult(_allPermissions);

    public IEnumerable<PermissionStereotype> GetDefaultStereotypes()
        =>
        [
            new PermissionStereotype
            {
                Name = OrchardCoreConstants.Roles.Administrator,
                Permissions = _allPermissions,
            },
        ];
}

/// <summary>
/// Provides the permission of the Account Team feature.
/// </summary>
internal sealed class AccountTeamPermissionProvider : IPermissionProvider
{
    private readonly IEnumerable<Permission> _allPermissions =
    [
        AccountsPermissions.ManageAccountTeams,
    ];

    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult(_allPermissions);

    public IEnumerable<PermissionStereotype> GetDefaultStereotypes()
        =>
        [
            new PermissionStereotype
            {
                Name = OrchardCoreConstants.Roles.Administrator,
                Permissions = _allPermissions,
            },
        ];
}
