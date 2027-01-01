namespace CrestApps.OrchardCore.Testing;

/// <summary>
/// A database a test host's tenants can run on.
/// </summary>
public enum TestDatabaseKind
{
    /// <summary>
    /// SQLite, one file per tenant. It needs no server.
    /// </summary>
    Sqlite,

    /// <summary>
    /// PostgreSQL, on the server in <see cref="TestDatabase.PostgreSqlConnectionVariable"/>.
    /// </summary>
    PostgreSql,

    /// <summary>
    /// SQL Server, on the server in <see cref="TestDatabase.SqlServerConnectionVariable"/>.
    /// </summary>
    SqlServer,
}
