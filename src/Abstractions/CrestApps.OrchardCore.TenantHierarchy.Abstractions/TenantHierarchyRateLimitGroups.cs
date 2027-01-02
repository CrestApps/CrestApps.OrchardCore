namespace CrestApps.OrchardCore.TenantHierarchy;

/// <summary>
/// The request limits of the module.
/// </summary>
public static class TenantHierarchyRateLimitGroups
{
    /// <summary>
    /// The page where an invited administrator sets a password.
    /// </summary>
    public const string SiteAdministrator = "site-administrator-invitation";
}
