using System.Data;
using System.Globalization;
using CrestApps.OrchardCore.SiteBackups.Core.Stores;
using CrestApps.OrchardCore.SiteBackups.Models;
using CrestApps.OrchardCore.SiteBackups.Services;
using Npgsql;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.SiteBackups.Core.Providers;

/// <summary>
/// Copies one database or one schema of a PostgreSQL server with <c>pg_dump</c>, and brings it back with
/// <c>pg_restore</c>.
/// </summary>
public sealed class PostgreSqlSiteBackupProvider : ISiteBackupProvider
{
    internal const string FormatPrefix = "pg_dump-";

    private readonly PostgreSqlTools _tools;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="PostgreSqlSiteBackupProvider"/> class.
    /// </summary>
    /// <param name="tools">The client tools of PostgreSQL.</param>
    /// <param name="clock">The clock.</param>
    public PostgreSqlSiteBackupProvider(PostgreSqlTools tools, IClock clock)
    {
        _tools = tools;
        _clock = clock;
    }

    /// <inheritdoc/>
    public string DatabaseProvider => SiteBackupsConstants.DatabaseProviders.PostgreSql;

    /// <inheritdoc/>
    public async Task<SiteDatabaseCopy> CopyAsync(SiteDatabase database, string folder, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrEmpty(folder);

        if (string.IsNullOrEmpty(database.Schema) && !string.IsNullOrEmpty(database.TablePrefix))
        {
            // The prefix of one site can begin with the prefix of another, so its tables can't be told apart for certain.
            throw new SiteBackupException(SiteBackupErrors.SharedTables);
        }

        try
        {
            await using var connection = await OpenAsync(database, cancellationToken);
            await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);

            // The rows are counted in the moment the dump shows, which the exported snapshot holds on to.
            var takenUtc = _clock.UtcNow;
            var snapshot = (string)await ScalarAsync(connection, "SELECT pg_export_snapshot()", cancellationToken);
            var rows = await CountRowsAsync(connection, database.Schema, cancellationToken);
            var tool = await _tools.FindAsync(PostgreSqlTools.Dump, connection.PostgreSqlVersion.Major, cancellationToken);
            var target = Path.Combine(folder, "database.dump");

            List<string> arguments =
            [
                "--format=custom",
                "--no-owner",
                "--no-privileges",
                "--no-password",
                $"--snapshot={snapshot}",
                $"--file={target}",
            ];

            if (!string.IsNullOrEmpty(database.Schema))
            {
                arguments.Add($"--schema={Quote(database.Schema)}");
            }

            await PostgreSqlTools.RunAsync(tool, arguments, database.ConnectionString, cancellationToken);

            return new SiteDatabaseCopy
            {
                FilePath = target,
                Format = FormatPrefix + tool.Major.ToString(CultureInfo.InvariantCulture),
                IsCompressed = true,
                ServerVersion = connection.ServerVersion,
                TakenUtc = takenUtc,
                Rows = rows,
            };
        }
        catch (NpgsqlException exception)
        {
            throw Unavailable(exception);
        }
    }

    /// <inheritdoc/>
    public async Task RestoreAsync(SiteBackupDatabase copy, string filePath, SiteDatabase target, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(copy);
        ArgumentException.ThrowIfNullOrEmpty(filePath);
        ArgumentNullException.ThrowIfNull(target);

        if (copy.Format?.StartsWith(FormatPrefix, StringComparison.Ordinal) != true ||
            !int.TryParse(copy.Format.AsSpan(FormatPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var writtenBy))
        {
            throw new SiteBackupException(SiteBackupErrors.DatabaseNotSupported, $"The format '{copy.Format}' isn't known.");
        }

        try
        {
            int major;

            await using (var connection = await OpenAsync(target, cancellationToken))
            {
                if ((await CountRowsAsync(connection, copy.Schema, cancellationToken)).Count > 0)
                {
                    throw new InvalidOperationException("A backup is never restored over tables that exist.");
                }

                major = connection.PostgreSqlVersion.Major;
            }

            // A dump is read by the version that wrote it or a newer one.
            var tool = await _tools.FindAsync(PostgreSqlTools.Restore, Math.Max(major, writtenBy), cancellationToken);

            await PostgreSqlTools.RunAsync(
                tool,
                [
                    "--no-owner",
                    "--no-privileges",
                    "--no-password",
                    "--exit-on-error",
                    "--single-transaction",
                    $"--dbname={new NpgsqlConnectionStringBuilder(target.ConnectionString).Database}",
                    filePath,
                ],
                target.ConnectionString,
                cancellationToken);
        }
        catch (NpgsqlException exception)
        {
            throw Unavailable(exception);
        }
    }

    /// <inheritdoc/>
    public async Task<Dictionary<string, long>> CountRowsAsync(SiteDatabase database, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(database);

        try
        {
            await using var connection = await OpenAsync(database, cancellationToken);

            return await CountRowsAsync(connection, database.Schema, cancellationToken);
        }
        catch (NpgsqlException exception)
        {
            throw Unavailable(exception);
        }
    }

    private static async Task<Dictionary<string, long>> CountRowsAsync(NpgsqlConnection connection, string schema, CancellationToken cancellationToken)
    {
        var tables = new List<(string Schema, string Table)>();

        await using (var command = connection.CreateCommand())
        {
            command.CommandTimeout = 0;
            command.CommandText = """
                SELECT n.nspname, c.relname
                FROM pg_catalog.pg_class c
                JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
                WHERE c.relkind IN ('r', 'p')
                    AND n.nspname NOT LIKE 'pg\_%'
                    AND n.nspname <> 'information_schema'
                    AND (@schema = '' OR n.nspname = @schema)
                ORDER BY n.nspname, c.relname
                """;
            command.Parameters.AddWithValue("schema", schema ?? string.Empty);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);

            while (await reader.ReadAsync(cancellationToken))
            {
                tables.Add((reader.GetString(0), reader.GetString(1)));
            }
        }

        var rows = new Dictionary<string, long>(StringComparer.Ordinal);

        foreach (var (owner, table) in tables)
        {
            var name = string.IsNullOrEmpty(schema) && owner != "public" ? $"{owner}.{table}" : table;
            rows[name] = (long)await ScalarAsync(connection, $"SELECT COUNT(*) FROM {Quote(owner)}.{Quote(table)}", cancellationToken);
        }

        return rows;
    }

    private static async Task<NpgsqlConnection> OpenAsync(SiteDatabase database, CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(database.ConnectionString) { Pooling = false }.ConnectionString);

        try
        {
            await connection.OpenAsync(cancellationToken);

            return connection;
        }
        catch
        {
            await connection.DisposeAsync();

            throw;
        }
    }

    private static async Task<object> ScalarAsync(NpgsqlConnection connection, string text, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandTimeout = 0;
        command.CommandText = text;

        return await command.ExecuteScalarAsync(cancellationToken);
    }

    private static string Quote(string identifier)
        => $"\"{identifier.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";

    // The message of the exception can name the server and the role, and its details the values of a row.
    private static SiteBackupException Unavailable(NpgsqlException exception)
        => new(
            DiskErrors.IsFull(exception.InnerException) ? SiteBackupErrors.DiskFull : SiteBackupErrors.DatabaseUnavailable,
            $"PostgreSQL answered {exception.SqlState ?? exception.GetType().Name}.",
            exception);
}
