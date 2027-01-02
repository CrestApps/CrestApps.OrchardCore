using System.Diagnostics;
using System.Globalization;
using System.Text;
using CrestApps.OrchardCore.SiteBackups.Core.Stores;
using CrestApps.OrchardCore.SiteBackups.Models;
using CrestApps.OrchardCore.SiteBackups.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.SiteBackups.Core.Providers;

/// <summary>
/// Copies a database of PostgreSQL as it was at a moment. PostgreSQL recovers a whole server and not one database, so a
/// second server is started in a folder here from a base backup, reads the log up to the moment, and answers only this
/// process while the one database is copied from it. How long that takes depends on the size of all databases of the server
/// and on how much was written since the base backup.
/// </summary>
public sealed class PostgreSqlMomentProvider : ISiteMomentProvider
{
    private const int DefaultPort = 5432;
    private const string ServerTool = "pg_ctl";
    private const string SettingsFile = "postgresql.conf";

    private readonly PostgreSqlTools _tools;
    private readonly PostgreSqlSiteBackupProvider _provider;
    private readonly SiteBackupsOptions _options;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="PostgreSqlMomentProvider"/> class.
    /// </summary>
    /// <param name="tools">The tools of PostgreSQL.</param>
    /// <param name="options">The host's configuration.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    public PostgreSqlMomentProvider(PostgreSqlTools tools, IOptions<SiteBackupsOptions> options, IClock clock, ILogger<PostgreSqlMomentProvider> logger)
    {
        ArgumentNullException.ThrowIfNull(options);

        _tools = tools;
        _provider = new PostgreSqlSiteBackupProvider(tools, clock);
        _options = options.Value;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc/>
    public string DatabaseProvider => SiteBackupDatabaseProviders.PostgreSql;

    /// <inheritdoc/>
    public SiteMomentRange GetRange(SiteDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);

        if (FindArchive(database) is not { } archive || PostgreSqlBaseBackup.List(archive.BaseBackupsFolder) is not [.., var oldest])
        {
            return null;
        }

        var to = GetEndOfLog(archive);

        return to > oldest.StartedUtc ? new SiteMomentRange(oldest.StartedUtc, to) : null;
    }

    /// <inheritdoc/>
    public async Task<SiteDatabaseCopy> CopyAsync(SiteDatabase database, DateTime momentUtc, string folder, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrEmpty(folder);

        if (!OperatingSystem.IsWindows() && Environment.IsPrivilegedProcess)
        {
            throw new SiteBackupException(SiteBackupErrors.RunsAsRoot);
        }

        var archive = FindArchive(database) ?? throw new SiteBackupException(SiteBackupErrors.MomentUnavailable, "No archive is configured for the server.");

        // A base backup is of use from its end, which it doesn't say. The one before it is for the moments while it was taken.
        foreach (var backup in PostgreSqlBaseBackup.List(archive.BaseBackupsFolder).Where(backup => backup.StartedUtc <= momentUtc).Take(2))
        {
            if (await TryCopyAsync(archive, backup, database, momentUtc, folder, cancellationToken) is { } copy)
            {
                return copy;
            }
        }

        throw new SiteBackupException(SiteBackupErrors.MomentUnavailable, "There is no base backup from before the moment.");
    }

    private async Task<SiteDatabaseCopy> TryCopyAsync(
        PostgreSqlArchiveOptions archive,
        PostgreSqlBaseBackup backup,
        SiteDatabase database,
        DateTime momentUtc,
        string folder,
        CancellationToken cancellationToken)
    {
        var tool = await _tools.FindAsync(ServerTool, backup.Major, cancellationToken);

        if (tool.Major != backup.Major)
        {
            throw new SiteBackupException(SiteBackupErrors.NoDatabaseTools, string.Create(CultureInfo.InvariantCulture, $"The server programs of PostgreSQL {backup.Major} aren't on this server."));
        }

        var data = Path.Combine(folder, "server");
        var log = Path.Combine(folder, "server.log");

        // The path of a socket is at most about 100 characters, so it isn't in the working folder.
        var socket = Directory.CreateTempSubdirectory("ca-").FullName;
        var source = new NpgsqlConnectionStringBuilder(database.ConnectionString);
        var connection = new NpgsqlConnectionStringBuilder
        {
            Host = socket,
            Port = DefaultPort,
            Database = source.Database,
            Username = source.Username,
            SslMode = SslMode.Disable,
        }.ConnectionString;

        try
        {
            CopyServer(backup.Folder, data, cancellationToken);
            WriteSettings(archive, data, socket, momentUtc);

            try
            {
                await PostgreSqlTools.RunAsync(
                    tool,
                    [
                        "start",
                        "--wait",
                        $"--timeout={(int)_options.TimeLimit.TotalSeconds}",
                        $"--pgdata={data}",
                        $"--log={log}",
                    ],
                    connectionString: null,
                    cancellationToken);
                await WaitForMomentAsync(data, connection, cancellationToken);
            }
            catch (SiteBackupException exception) when (exception.Error == SiteBackupErrors.DatabaseUnavailable)
            {
                var reason = ReadEnd(log);

                if (reason.Contains("before consistent recovery point", StringComparison.Ordinal))
                {
                    return null;
                }

                if (reason.Contains("before configured recovery target was reached", StringComparison.Ordinal))
                {
                    throw new SiteBackupException(SiteBackupErrors.MomentUnavailable, "The log ends before the moment.");
                }

                _logger.LogError("The PostgreSQL server that recovers a site to a moment did not start: {Reason}", reason);

                throw;
            }

            var copy = await _provider.CopyAsync(
                new SiteDatabase
                {
                    Provider = database.Provider,
                    Schema = database.Schema,
                    TablePrefix = database.TablePrefix,
                    ConnectionString = connection,
                },
                folder,
                cancellationToken);
            copy.TakenUtc = momentUtc;

            return copy;
        }
        finally
        {
            await StopAsync(tool, data);
            Directory.Delete(socket, recursive: true);

            if (Directory.Exists(data))
            {
                Directory.Delete(data, recursive: true);
            }
        }
    }

    // The program that starts the server comes back while the server still reads its log. Until it is at the moment it
    // turns everybody away, and when the log ends before the moment it stops.
    private async Task WaitForMomentAsync(string data, string connectionString, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var single = new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false }.ConnectionString;

        while (true)
        {
            try
            {
                await using var connection = new NpgsqlConnection(single);
                await connection.OpenAsync(cancellationToken);

                return;
            }
            catch (PostgresException exception) when (exception.SqlState != PostgresErrorCodes.CannotConnectNow)
            {
                // It answers, and what is wrong with the database is said when it is copied.
                return;
            }
            catch (NpgsqlException exception)
            {
                if (!File.Exists(Path.Combine(data, "postmaster.pid")) || Stopwatch.GetElapsedTime(started) > _options.TimeLimit)
                {
                    throw new SiteBackupException(SiteBackupErrors.DatabaseUnavailable, "The server did not reach the moment.", exception);
                }
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken);
        }
    }

    private async Task StopAsync(PostgreSqlTool tool, string data)
    {
        if (!File.Exists(Path.Combine(data, "postmaster.pid")))
        {
            return;
        }

        try
        {
            await PostgreSqlTools.RunAsync(tool, ["stop", "--wait", "--mode=immediate", $"--pgdata={data}"], connectionString: null, CancellationToken.None);
        }
        catch (SiteBackupException exception)
        {
            // It ends by itself when its folder is gone.
            _logger.LogError(exception, "The PostgreSQL server that recovered a site to a moment could not be stopped.");
        }
    }

    // The second server must never reach what belongs to the live one, so a base backup with links, which is one with
    // tablespaces or a log on another disk, is refused.
    private static void CopyServer(string source, string target, CancellationToken cancellationToken)
    {
        var folders = new Stack<(DirectoryInfo Source, string Target)>();
        folders.Push((new DirectoryInfo(source), target));

        try
        {
            while (folders.TryPop(out var current))
            {
                CreatePrivate(current.Target);

                foreach (var entry in current.Source.EnumerateFileSystemInfos())
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    if (entry.LinkTarget is not null)
                    {
                        throw new SiteBackupException(SiteBackupErrors.MomentUnavailable, $"The base backup holds the link '{entry.Name}'. A server with tablespaces can't be recovered here.");
                    }

                    var path = Path.Combine(current.Target, entry.Name);

                    if (entry is DirectoryInfo folder)
                    {
                        folders.Push((folder, path));
                    }
                    else
                    {
                        ((FileInfo)entry).CopyTo(path);
                    }
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new SiteBackupException(
                DiskErrors.IsFull(exception) ? SiteBackupErrors.DiskFull : SiteBackupErrors.FolderUnavailable,
                "The base backup couldn't be copied.",
                exception);
        }
    }

    private static void WriteSettings(PostgreSqlArchiveOptions archive, string data, string socket, DateTime momentUtc)
    {
        // What was set on the live server with ALTER SYSTEM would go before the settings here.
        File.WriteAllText(Path.Combine(data, "postgresql.auto.conf"), string.Empty);
        File.Delete(Path.Combine(data, "standby.signal"));
        File.Delete(Path.Combine(data, "postmaster.pid"));
        File.WriteAllText(Path.Combine(data, "recovery.signal"), string.Empty);

        // Only this user can open the folder of the socket, and there is no other way in.
        File.WriteAllText(Path.Combine(data, "crestapps-hba.conf"), "local all all trust\n");
        File.WriteAllText(Path.Combine(data, "crestapps-ident.conf"), string.Empty);

        var command = string.IsNullOrWhiteSpace(archive.RestoreCommand)
            ? CreateCopyCommand(archive.LogFolder)
            : archive.RestoreCommand;
        var settings = new StringBuilder();
        Add("listen_addresses", string.Empty);
        Add("unix_socket_directories", socket);
        Add("unix_socket_permissions", "0700");
        Add("port", DefaultPort.ToString(CultureInfo.InvariantCulture));
        Add("hba_file", Path.Combine(data, "crestapps-hba.conf"));
        Add("ident_file", Path.Combine(data, "crestapps-ident.conf"));
        Add("restore_command", command);
        Add("recovery_target_time", momentUtc.ToString("yyyy-MM-dd HH:mm:ss.ffffff", CultureInfo.InvariantCulture) + "+00");
        Add("recovery_target_action", "promote");
        Add("archive_mode", "off");
        Add("hot_standby", "off");
        Add("ssl", "off");
        Add("autovacuum", "off");
        Add("logging_collector", "off");
        Add("log_destination", "stderr");
        Add("lc_messages", "C");
        Add("max_wal_size", "4GB");

        // The copy is thrown away in a moment, so nothing is lost when the power fails.
        Add("fsync", "off");
        Add("full_page_writes", "off");
        File.WriteAllText(Path.Combine(data, SettingsFile), settings.ToString());

        void Add(string name, string value)
            => settings.Append(name).Append(" = '").Append(value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("'", "''", StringComparison.Ordinal)).Append("'\n");
    }

    private static string CreateCopyCommand(string folder)
    {
        // A percent sign begins a placeholder of PostgreSQL.
        var source = Path.Combine(Path.GetFullPath(folder), "%f").Replace("%", "%%", StringComparison.Ordinal).Replace("%%f", "%f", StringComparison.Ordinal);

        return OperatingSystem.IsWindows()
            ? $"copy \"{source.Replace('/', '\\')}\" \"%p\""
            : $"cp '{source.Replace("'", "'\\''", StringComparison.Ordinal)}' '%p'";
    }

    private static void CreatePrivate(string folder)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(folder);
        }
        else
        {
            Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    private static string ReadEnd(string log)
    {
        const int length = 2_000;

        if (!File.Exists(log))
        {
            return string.Empty;
        }

        var text = File.ReadAllText(log);

        return text.Length > length ? text[^length..] : text;
    }

    private DateTime GetEndOfLog(PostgreSqlArchiveOptions archive)
    {
        // A tool keeps the log in its own way, and then the moment is tried.
        if (!string.IsNullOrWhiteSpace(archive.RestoreCommand) || string.IsNullOrWhiteSpace(archive.LogFolder))
        {
            return _clock.UtcNow;
        }

        return Directory.Exists(archive.LogFolder)
            ? new DirectoryInfo(archive.LogFolder).EnumerateFiles().Select(file => file.LastWriteTimeUtc).DefaultIfEmpty().Max()
            : default;
    }

    private PostgreSqlArchiveOptions FindArchive(SiteDatabase database)
    {
        var connection = new NpgsqlConnectionStringBuilder(database.ConnectionString);

        return (_options.PostgreSqlArchives ?? []).FirstOrDefault(archive => IsServer(archive.Server, connection));
    }

    private static bool IsServer(string server, NpgsqlConnectionStringBuilder connection)
        => string.Equals(server, string.Create(CultureInfo.InvariantCulture, $"{connection.Host}:{connection.Port}"), StringComparison.OrdinalIgnoreCase) ||
            (connection.Port == DefaultPort && string.Equals(server, connection.Host, StringComparison.OrdinalIgnoreCase));
}
