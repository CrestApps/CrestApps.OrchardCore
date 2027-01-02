namespace CrestApps.OrchardCore.TenantHierarchy;

/// <summary>
/// The e-mails a parent tenant sends.
/// </summary>
public static class TenantHierarchyEmails
{
    /// <summary>
    /// The group their kinds belong to.
    /// </summary>
    public const string Group = "Tenant hierarchy";

    /// <summary>
    /// The invitation of the first administrator of a child tenant.
    /// </summary>
    public const string AdministratorInvitation = "child-tenant-administrator-invitation";
}
