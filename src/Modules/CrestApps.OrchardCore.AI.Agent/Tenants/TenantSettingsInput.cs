using CrestApps.Core.AI.Extensions;
using Microsoft.Extensions.AI;
using OrchardCore.Data;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.AI.Agent.Tenants;

/// <summary>
/// The address and the database a tenant would get from a tool call. They are checked here before any tenant settings
/// change.
/// </summary>
internal sealed class TenantSettingsInput : IDbConnectionInfo
{
    /// <summary>
    /// Gets or sets the name of the tenant.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the host names of the tenant, separated by commas or spaces.
    /// </summary>
    public string RequestUrlHost { get; set; }

    /// <summary>
    /// Gets or sets the URL prefix of the tenant.
    /// </summary>
    public string RequestUrlPrefix { get; set; }

    /// <summary>
    /// Gets or sets the value of the database provider, such as SqlConnection.
    /// </summary>
    public string DatabaseProvider { get; set; }

    /// <summary>
    /// Gets or sets the connection string.
    /// </summary>
    public string ConnectionString { get; set; }

    /// <summary>
    /// Gets or sets the table prefix.
    /// </summary>
    public string TablePrefix { get; set; }

    /// <summary>
    /// Gets or sets the database schema.
    /// </summary>
    public string Schema { get; set; }

    /// <summary>
    /// Reads the arguments of a tool call.
    /// </summary>
    /// <param name="arguments">The arguments of the call.</param>
    /// <param name="name">The name of the tenant.</param>
    /// <param name="current">The settings an argument that is not given keeps.</param>
    /// <returns>The address and the database of the tenant.</returns>
    public static TenantSettingsInput Read(AIFunctionArguments arguments, string name, ShellSettings current)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(current);

        return new TenantSettingsInput
        {
            Name = name,
            RequestUrlHost = arguments.GetFirstValueOrDefault("requestUrlHost", current.RequestUrlHost)?.Trim(),
            RequestUrlPrefix = arguments.GetFirstValueOrDefault("requestUrlPrefix", current.RequestUrlPrefix)?.Trim(),
            DatabaseProvider = arguments.GetFirstValueOrDefault("databaseProvider", current["DatabaseProvider"])?.Trim(),
            ConnectionString = arguments.GetFirstValueOrDefault("connectionString", current["ConnectionString"]),
            TablePrefix = arguments.GetFirstValueOrDefault("tablePrefix", current["TablePrefix"])?.Trim(),
            Schema = arguments.GetFirstValueOrDefault("schema", current["Schema"])?.Trim(),
        };
    }
}
