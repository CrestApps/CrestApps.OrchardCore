using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.DataConnectors.SqlServer;

/// <summary>
/// Which SQL Server sign-in modes act as the host process, and where they may be used.
/// </summary>
public static class SqlServerHostIdentity
{
    /// <summary>
    /// Whether the mode signs in as the host process rather than with credentials the tenant entered.
    /// </summary>
    /// <param name="authentication">The sign-in mode.</param>
    public static bool IsHostIdentity(SqlServerAuthenticationType authentication)
        => authentication is SqlServerAuthenticationType.Integrated
            or SqlServerAuthenticationType.EntraManagedIdentity
            or SqlServerAuthenticationType.EntraDefault;

    /// <summary>
    /// Whether the host-identity modes may be used on this tenant: the default tenant, or any tenant when the host
    /// allows it.
    /// </summary>
    /// <param name="shellSettings">The settings of the current tenant.</param>
    /// <param name="options">The host's options.</param>
    public static bool IsAllowed(ShellSettings shellSettings, SqlServerHostIdentityOptions options)
        => shellSettings?.IsDefaultShell() == true || options?.AllowHostIdentity == true;
}
