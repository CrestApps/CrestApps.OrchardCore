namespace CrestApps.OrchardCore.Accounts.Models;

/// <summary>
/// How the Account Members feature ties an account's admins to the site's roles. A tenant sets it in its configuration
/// (<c>CrestApps:Accounts:Members</c>); a module that sets up a portal, such as PSA, names its own role.
/// </summary>
public sealed class AccountMembersOptions
{
    /// <summary>
    /// Gets or sets the site role every admin of a published account is put in, and taken out of when they are no longer
    /// the admin of any account; empty to put nobody in a role. The role marks who manages an account for the others, so
    /// Orchard Core's settings can treat them apart, such as requiring them to sign in with two factors. Give it no
    /// permissions: what an account admin may do comes with the account, not with the role.
    /// </summary>
    public string AdministratorRoleName { get; set; }
}
