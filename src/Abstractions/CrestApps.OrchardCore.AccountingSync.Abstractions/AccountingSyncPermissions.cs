using CrestApps.OrchardCore.DataConnectors;
using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AccountingSync;

/// <summary>
/// The permissions of accounting sync.
/// </summary>
public static class AccountingSyncPermissions
{
    /// <summary>
    /// Lets a user connect the site to outside systems: Settings &gt; Integrations. It is the one integration permission
    /// every connector shares.
    /// </summary>
    public static readonly Permission ManageIntegrations = IntegrationPermissions.ManageIntegrations;

    /// <summary>
    /// Lets a user manage the accounting mappings, export a document now and retry a failed sync.
    /// </summary>
    public static readonly Permission ManageAccountingSync = new("ManageAccountingSync", LocalizationSource.Create("Manage the accounting mappings and retry the accounting sync", typeof(AccountingSyncPermissions)), [ManageIntegrations]);

    /// <summary>
    /// Lets a user see the accounting sync log.
    /// </summary>
    public static readonly Permission ViewAccountingSyncLog = new("ViewAccountingSyncLog", LocalizationSource.Create("View the accounting sync log", typeof(AccountingSyncPermissions)), [ManageAccountingSync]);

    /// <summary>
    /// Lets a user see the amounts of the accounting sync log, in its list and its data set. Managing the sync doesn't
    /// imply it.
    /// </summary>
    public static readonly Permission ViewAccountingFinancials = new("ViewAccountingFinancials", LocalizationSource.Create("View the amounts of the accounting sync", typeof(AccountingSyncPermissions)));
}
