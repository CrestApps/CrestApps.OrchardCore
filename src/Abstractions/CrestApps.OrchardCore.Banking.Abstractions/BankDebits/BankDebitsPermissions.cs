using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Banking.BankDebits;

/// <summary>
/// The permissions of bank debits. Sending the files needs the permissions of ACH Origination.
/// </summary>
public static class BankDebitsPermissions
{
    /// <summary>
    /// Make bank files of debits, cancel debits, settle those that need a person, and change the settings.
    /// </summary>
    public static readonly Permission ManageBankDebits = new("ManageBankDebits", LocalizationSource.Create("Manage bank debits and their settings", typeof(BankDebitsPermissions)));

    /// <summary>
    /// See the debits. Account numbers show only their last digits.
    /// </summary>
    public static readonly Permission ViewBankDebits = new("ViewBankDebits", LocalizationSource.Create("View bank debits", typeof(BankDebitsPermissions)), [ManageBankDebits]);
}
