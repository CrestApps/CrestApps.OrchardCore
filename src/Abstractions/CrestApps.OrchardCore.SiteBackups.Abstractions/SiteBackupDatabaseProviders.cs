namespace CrestApps.OrchardCore.SiteBackups;

/// <summary>
/// The kinds of databases, by the names Orchard Core gives their providers.
/// </summary>
public static class SiteBackupDatabaseProviders
{
    /// <summary>
    /// A SQLite file.
    /// </summary>
    public const string Sqlite = "Sqlite";

    /// <summary>
    /// A PostgreSQL server.
    /// </summary>
    public const string PostgreSql = "Postgres";
}
