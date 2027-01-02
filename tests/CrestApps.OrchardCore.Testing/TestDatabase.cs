namespace CrestApps.OrchardCore.Testing;

/// <summary>
/// Chooses the database test tenants run on: the one in <see cref="OrchardTestHostOptions.Database"/>, otherwise SQLite, one
/// file per tenant, unless <see cref="SqlServerConnectionVariable"/> or <see cref="PostgreSqlConnectionVariable"/> holds a
/// connection string. On a server, the host creates one database for the run and gives every tenant its own table prefix in
/// it, as a real multi-tenant site does.
/// </summary>
public static class TestDatabase
{
    /// <summary>
    /// The environment variable that holds the SQL Server connection string. The login must be able to create and drop
    /// a database, for example the <c>sa</c> login of a disposable container.
    /// </summary>
    public const string SqlServerConnectionVariable = "CRESTAPPS_TEST_SQLSERVER_CONNECTION";

    /// <summary>
    /// The environment variable that holds the PostgreSQL connection string. The role must be able to create and drop
    /// a database, for example the <c>postgres</c> role of a disposable container.
    /// </summary>
    public const string PostgreSqlConnectionVariable = "CRESTAPPS_TEST_POSTGRES_CONNECTION";

    /// <summary>
    /// Gets the SQL Server connection string, or <see langword="null"/> when none is set.
    /// </summary>
    public static string SqlServerConnectionString => Read(SqlServerConnectionVariable);

    /// <summary>
    /// Gets the PostgreSQL connection string, or <see langword="null"/> when none is set.
    /// </summary>
    public static string PostgreSqlConnectionString => Read(PostgreSqlConnectionVariable);

    /// <summary>
    /// Returns whether a database can be used on this machine, so that a test of it can skip.
    /// </summary>
    /// <param name="kind">The database.</param>
    /// <returns><see langword="true"/> for SQLite, and for a server whose variable is set.</returns>
    public static bool IsAvailable(TestDatabaseKind kind) => kind switch
    {
        TestDatabaseKind.PostgreSql => PostgreSqlConnectionString is not null,
        TestDatabaseKind.SqlServer => SqlServerConnectionString is not null,
        _ => true,
    };

    /// <summary>
    /// Returns the database a host runs on.
    /// </summary>
    /// <param name="requested">The host's own choice, or <see langword="null"/> to follow the variables.</param>
    /// <returns>The database.</returns>
    /// <exception cref="InvalidOperationException">Both variables are set and the host chose none, or the chosen server's
    /// variable is not set.</exception>
    public static TestDatabaseKind Choose(TestDatabaseKind? requested)
        => Choose(requested, SqlServerConnectionString is not null, PostgreSqlConnectionString is not null);

    internal static TestDatabaseKind Choose(TestDatabaseKind? requested, bool hasSqlServer, bool hasPostgreSql) => requested switch
    {
        TestDatabaseKind.SqlServer when !hasSqlServer => throw new InvalidOperationException($"Set {SqlServerConnectionVariable} to run a test site on SQL Server."),
        TestDatabaseKind.PostgreSql when !hasPostgreSql => throw new InvalidOperationException($"Set {PostgreSqlConnectionVariable} to run a test site on PostgreSQL."),
        { } kind => kind,
        null when hasSqlServer && hasPostgreSql => throw new InvalidOperationException($"{SqlServerConnectionVariable} and {PostgreSqlConnectionVariable} are both set. Unset one, or choose with {nameof(OrchardTestHostOptions)}.{nameof(OrchardTestHostOptions.Database)}."),
        null when hasSqlServer => TestDatabaseKind.SqlServer,
        null when hasPostgreSql => TestDatabaseKind.PostgreSql,
        null => TestDatabaseKind.Sqlite,
    };

    private static string Read(string variable)
        => Environment.GetEnvironmentVariable(variable) is { Length: > 0 } value && !string.IsNullOrWhiteSpace(value) ? value : null;
}
