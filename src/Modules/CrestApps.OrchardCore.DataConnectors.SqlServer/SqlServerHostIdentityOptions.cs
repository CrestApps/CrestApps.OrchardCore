namespace CrestApps.OrchardCore.DataConnectors.SqlServer;

/// <summary>
/// Host settings for SQL Server connections, bound from the <c>CrestApps:DataConnectors:SqlServer</c> configuration
/// section, which only the host's operator controls.
/// </summary>
public sealed class SqlServerHostIdentityOptions
{
    /// <summary>
    /// The configuration section the options are bound from.
    /// </summary>
    public const string SectionName = "CrestApps:DataConnectors:SqlServer";

    /// <summary>
    /// Gets or sets a value indicating whether tenants other than the default one may sign in as the host (its Windows
    /// account, managed identity or default Entra credential). Off by default.
    /// </summary>
    public bool AllowHostIdentity { get; set; }
}
