using OrchardCore.Data;

namespace CrestApps.OrchardCore.Psa.IntegrationTests;

/// <summary>
/// Chooses the database the PSA tenants run on: SQLite, one file per tenant, unless the
/// <see cref="SqlServerConnectionVariable"/> environment variable holds a SQL Server connection string. With SQL Server,
/// the test host creates one database for the run and gives every tenant its own table prefix in it, as a real
/// multi-tenant SQL Server site does.
/// </summary>
public static class PsaDatabase
{
    /// <summary>
    /// The environment variable that holds the SQL Server connection string. The login must be able to create and drop
    /// a database, for example the <c>sa</c> login of a disposable container.
    /// </summary>
    public const string SqlServerConnectionVariable = "PSA_SQLSERVER_CONNECTION";

    /// <summary>
    /// Gets the SQL Server connection string, or <see langword="null"/> when the tests run on SQLite.
    /// </summary>
    public static string SqlServerConnectionString
    {
        get
        {
            var value = Environment.GetEnvironmentVariable(SqlServerConnectionVariable);

            return string.IsNullOrWhiteSpace(value) ? null : value;
        }
    }

    /// <summary>
    /// Gets whether the tests run on SQL Server.
    /// </summary>
    public static bool IsSqlServer => SqlServerConnectionString is not null;

    /// <summary>
    /// Gets the Orchard Core database provider of the tenants.
    /// </summary>
    public static string Provider => IsSqlServer ? DatabaseProviderValue.SqlConnection : DatabaseProviderValue.Sqlite;

    /// <summary>
    /// Skips the calling test unless the tests run on SQL Server, for a test that only means something on a server
    /// database (row locks, concurrent writers, the SQL Server dialect).
    /// </summary>
    public static void SkipUnlessSqlServer()
    {
        if (!IsSqlServer)
        {
            Assert.Skip($"Set {SqlServerConnectionVariable} to a SQL Server connection string to run this test.");
        }
    }
}
