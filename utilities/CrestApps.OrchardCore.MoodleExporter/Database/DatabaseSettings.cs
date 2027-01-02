namespace CrestApps.OrchardCore.MoodleExporter.Database;

/// <summary>
/// How to reach the database of a Moodle.
/// </summary>
internal sealed record DatabaseSettings
{
    /// <summary>
    /// Gets a value indicating whether it is PostgreSQL. Otherwise it is MySQL or MariaDB.
    /// </summary>
    public bool IsPostgreSql { get; init; }

    /// <summary>
    /// Gets the host.
    /// </summary>
    public string Host { get; init; }

    /// <summary>
    /// Gets the port, or 0 for the usual one.
    /// </summary>
    public uint Port { get; init; }

    /// <summary>
    /// Gets the path of the socket, when the database is reached through one.
    /// </summary>
    public string Socket { get; init; }

    /// <summary>
    /// Gets the name of the database.
    /// </summary>
    public string Name { get; init; }

    /// <summary>
    /// Gets the account.
    /// </summary>
    public string User { get; init; }

    /// <summary>
    /// Gets the password.
    /// </summary>
    public string Password { get; init; }

    /// <summary>
    /// Gets what the names of the tables begin with.
    /// </summary>
    public string Prefix { get; init; }
}
