using CrestApps.OrchardCore.SiteBackups.Core.Stores;
using CrestApps.OrchardCore.SiteBackups.Models;
using CrestApps.OrchardCore.SiteBackups.Services;
using Microsoft.Data.Sqlite;
using OrchardCore.Modules;
using SQLitePCL;

namespace CrestApps.OrchardCore.SiteBackups.Core.Providers;

/// <summary>
/// Copies a SQLite database with SQLite's own backup, which shows one moment even while the site writes.
/// </summary>
public sealed class SqliteSiteBackupProvider : ISiteBackupProvider
{
    internal const string Format = "sqlite";

    private const int AllPages = -1;

    private static readonly TimeSpan _longestWait = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan _wait = TimeSpan.FromMilliseconds(50);

    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="SqliteSiteBackupProvider"/> class.
    /// </summary>
    /// <param name="clock">The clock.</param>
    public SqliteSiteBackupProvider(IClock clock)
    {
        _clock = clock;
    }

    /// <inheritdoc/>
    public string DatabaseProvider => SiteBackupsConstants.DatabaseProviders.Sqlite;

    /// <inheritdoc/>
    public async Task<SiteDatabaseCopy> CopyAsync(SiteDatabase database, string folder, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrEmpty(folder);

        var source = GetFile(database);

        if (!File.Exists(source))
        {
            throw new SiteBackupException(SiteBackupErrors.DatabaseUnavailable, "The SQLite file is gone.");
        }

        var target = Path.Combine(folder, "database.db");

        // SQLite works on the calling thread.
        var takenUtc = await Task.Run(() => Copy(source, target, cancellationToken), cancellationToken);

        return new SiteDatabaseCopy
        {
            FilePath = target,
            Format = Format,
            ServerVersion = raw.sqlite3_libversion().utf8_to_string(),
            TakenUtc = takenUtc,
            Rows = await CountRowsAsync(new SiteDatabase { ConnectionString = Connect(target, SqliteOpenMode.ReadWrite) }, cancellationToken),
            DatabaseFiles = [source, source + "-wal", source + "-shm", source + "-journal"],
        };
    }

    /// <inheritdoc/>
    public async Task RestoreAsync(SiteBackupDatabase copy, string filePath, SiteDatabase target, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(copy);
        ArgumentException.ThrowIfNullOrEmpty(filePath);
        ArgumentNullException.ThrowIfNull(target);

        if (copy.Format != Format)
        {
            throw new SiteBackupException(SiteBackupErrors.DatabaseNotSupported, $"The format '{copy.Format}' isn't known.");
        }

        var file = GetFile(target);

        if (File.Exists(file))
        {
            throw new InvalidOperationException("A backup is never restored over a database that exists.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(file));

        try
        {
            await using var source = File.OpenRead(filePath);
            await using var destination = new FileStream(file, FileMode.CreateNew, FileAccess.Write);
            await source.CopyToAsync(destination, cancellationToken);
        }
        catch (IOException exception) when (DiskErrors.IsFull(exception))
        {
            throw new SiteBackupException(SiteBackupErrors.DiskFull, "The database couldn't be written.", exception);
        }
    }

    /// <inheritdoc/>
    public async Task<Dictionary<string, long>> CountRowsAsync(SiteDatabase database, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(database);

        await using var connection = new SqliteConnection(Connect(GetFile(database), SqliteOpenMode.ReadWrite));
        await connection.OpenAsync(cancellationToken);

        var tables = new List<string>();

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite\\_%' ESCAPE '\\' ORDER BY name";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);

            while (await reader.ReadAsync(cancellationToken))
            {
                tables.Add(reader.GetString(0));
            }
        }

        var rows = new Dictionary<string, long>(StringComparer.Ordinal);

        foreach (var table in tables)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = $"SELECT COUNT(*) FROM \"{table.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
            rows[table] = (long)await command.ExecuteScalarAsync(cancellationToken);
        }

        return rows;
    }

    // All pages are copied in one step under one read lock. In smaller steps, a write in between would start the copy over,
    // and a busy site would never be copied.
    private DateTime Copy(string source, string target, CancellationToken cancellationToken)
    {
        try
        {
            using var from = new SqliteConnection(Connect(source, SqliteOpenMode.ReadWrite));
            using var to = new SqliteConnection(Connect(target, SqliteOpenMode.ReadWriteCreate));
            from.Open();
            to.Open();

            var takenUtc = CopyPages(from, to, cancellationToken);
            Check(to);

            return takenUtc;
        }
        catch (SqliteException exception)
        {
            throw new SiteBackupException(
                DiskErrors.IsFull(exception) ? SiteBackupErrors.DiskFull : SiteBackupErrors.DatabaseUnavailable,
                $"SQLite answered {exception.SqliteErrorCode}.",
                exception);
        }
    }

    private DateTime CopyPages(SqliteConnection from, SqliteConnection to, CancellationToken cancellationToken)
    {
        using var backup = raw.sqlite3_backup_init(to.Handle, "main", from.Handle, "main");

        if (backup.IsInvalid)
        {
            SqliteException.ThrowExceptionForRC(raw.sqlite3_errcode(to.Handle), to.Handle);
        }

        var started = _clock.UtcNow;
        var waited = TimeSpan.Zero;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var takenUtc = _clock.UtcNow;
            var result = raw.sqlite3_backup_step(backup, AllPages);

            switch (result)
            {
                case raw.SQLITE_DONE:
                    return takenUtc;

                case raw.SQLITE_BUSY or raw.SQLITE_LOCKED when waited < _longestWait:
                    // The site is writing. It is let through.
                    Thread.Sleep(_wait);
                    waited += _wait;

                    break;

                case raw.SQLITE_OK:
                    break;

                default:
                    throw new SqliteException($"The backup that began at {started:O} ended with {result}.", result);
            }
        }
    }

    private static void Check(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA quick_check(1)";

        if (command.ExecuteScalar() is not "ok")
        {
            throw new SiteBackupException(SiteBackupErrors.DatabaseUnavailable, "The SQLite file is damaged.");
        }
    }

    private static string GetFile(SiteDatabase database)
        => Path.GetFullPath(new SqliteConnectionStringBuilder(database.ConnectionString).DataSource);

    // A pooled connection would keep the file open after the copy.
    private static string Connect(string file, SqliteOpenMode mode)
        => new SqliteConnectionStringBuilder { DataSource = file, Mode = mode, Pooling = false }.ToString();
}
