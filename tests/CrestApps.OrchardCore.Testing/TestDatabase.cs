using OrchardCore.Data;

namespace CrestApps.OrchardCore.Testing;

/// <summary>
/// Chooses the database test tenants run on: SQLite, one file per tenant, unless the
/// <see cref="SqlServerConnectionVariable"/> environment variable holds a SQL Server connection string. With SQL Server,
/// the host creates one database for the run and gives every tenant its own table prefix in it, as a real multi-tenant
/// SQL Server site does.
/// </summary>
public static class TestDatabase
{
    /// <summary>
    /// The environment variable that holds the SQL Server connection string. The login must be able to create and drop
    /// a database, for example the <c>sa</c> login of a disposable container.
    /// </summary>
    public const string SqlServerConnectionVariable = "CRESTAPPS_TEST_SQLSERVER_CONNECTION";

    /// <summary>
    /// Gets the SQL Server connection string, or <see langword="null"/> when the tests run on SQLite.
    /// </summary>
    public static string SqlServerConnectionString
        => Environment.GetEnvironmentVariable(SqlServerConnectionVariable) is { Length: > 0 } value && !string.IsNullOrWhiteSpace(value) ? value : null;

    /// <summary>
    /// Gets whether the tests run on SQL Server.
    /// </summary>
    public static bool IsSqlServer => SqlServerConnectionString is not null;

    /// <summary>
    /// Gets the Orchard Core database provider of the tenants.
    /// </summary>
    public static string Provider => IsSqlServer ? DatabaseProviderValue.SqlConnection : DatabaseProviderValue.Sqlite;
}
