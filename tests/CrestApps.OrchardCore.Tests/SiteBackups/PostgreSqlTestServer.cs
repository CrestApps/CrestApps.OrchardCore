using System.Diagnostics;
using CrestApps.OrchardCore.SiteBackups.Core;
using CrestApps.OrchardCore.SiteBackups.Core.Providers;
using Npgsql;

namespace CrestApps.OrchardCore.Tests.SiteBackups;

/// <summary>
/// A PostgreSQL server of its own that keeps its log in a folder, like the server of a host that can restore a site to any
/// moment. It needs the server programs of PostgreSQL here, and a user other than root.
/// </summary>
internal sealed class PostgreSqlTestServer : IAsyncDisposable
{
    private const string User = "owner";

    private readonly string _tools;
    private readonly string _root = Directory.CreateTempSubdirectory("ca-pg-").FullName;

    private PostgreSqlTestServer(string tools)
    {
        _tools = tools;
        Directory.CreateDirectory(LogFolder);
        Directory.CreateDirectory(BaseBackupsFolder);
    }

    public string LogFolder => Path.Combine(_root, "log");

    public string BaseBackupsFolder => Path.Combine(_root, "base");

    public PostgreSqlArchiveOptions Archive => new() { Server = _root, BaseBackupsFolder = BaseBackupsFolder, LogFolder = LogFolder };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Data => Path.Combine(_root, "data");

    /// <summary>
    /// Starts the server, or skips the test where it can't run.
    /// </summary>
    /// <returns>The server.</returns>
    public static async Task<PostgreSqlTestServer> StartAsync()
    {
        Assert.SkipWhen(!OperatingSystem.IsLinux() || Environment.IsPrivilegedProcess, "PostgreSQL refuses to start a server for root.");
        PostgreSqlTool tool = null;

        try
        {
            tool = await new PostgreSqlTools(Microsoft.Extensions.Options.Options.Create(new SiteBackupsOptions())).FindAsync("initdb", 13, Token);
        }
        catch (OrchardCore.SiteBackups.SiteBackupException)
        {
            Assert.Skip("The server programs of PostgreSQL aren't on this machine.");
        }

        var server = new PostgreSqlTestServer(Path.GetDirectoryName(tool.FilePath));
        await server.RunAsync("initdb", "--pgdata=" + server.Data, "--username=" + User, "--auth=trust", "--encoding=UTF8", "--locale=C", "--no-sync");
        await File.AppendAllTextAsync(Path.Combine(server.Data, "postgresql.conf"), $"""

            listen_addresses = ''
            unix_socket_directories = '{server._root}'
            archive_mode = on
            archive_command = 'cp %p {server.LogFolder}/%f'
            timezone = 'UTC'
            log_timezone = 'UTC'
            fsync = off
            """, Token);
        await server.RunAsync("pg_ctl", "start", "--wait", "--pgdata=" + server.Data, "--log=" + Path.Combine(server._root, "server.log"));

        return server;
    }

    public string GetConnectionString(string database)
        => new NpgsqlConnectionStringBuilder { Host = _root, Database = database, Username = User, Pooling = false, CommandTimeout = 0 }.ConnectionString;

    public async Task<object> ExecuteAsync(string database, string sql)
    {
        await using var connection = new NpgsqlConnection(GetConnectionString(database));
        await connection.OpenAsync(Token);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        return await command.ExecuteScalarAsync(Token);
    }

    /// <summary>
    /// Takes a base backup of the whole server.
    /// </summary>
    /// <param name="name">The name of its folder.</param>
    /// <returns>A task that ends when it is complete.</returns>
    public Task TakeBaseBackupAsync(string name)
        => RunAsync("pg_basebackup", "--pgdata=" + Path.Combine(BaseBackupsFolder, name), "--host=" + _root, "--username=" + User, "--checkpoint=fast", "--wal-method=none", "--no-sync");

    /// <summary>
    /// Hands the log that was written so far to the archive.
    /// </summary>
    /// <returns>A task that ends when it is there.</returns>
    public async Task ArchiveLogAsync()
    {
        // The server marks a file of the log as done once it is copied.
        using var changed = new SemaphoreSlim(0);
        using var watcher = new FileSystemWatcher(Path.Combine(Data, "pg_wal", "archive_status"));
        watcher.Renamed += (_, _) => changed.Release();
        watcher.Deleted += (_, _) => changed.Release();
        watcher.EnableRaisingEvents = true;

        var file = (string)await ExecuteAsync("postgres", "SELECT pg_walfile_name(pg_switch_wal())");

        while (!File.Exists(Path.Combine(LogFolder, file)) || File.Exists(Path.Combine(watcher.Path, file + ".ready")))
        {
            Assert.True(await changed.WaitAsync(TimeSpan.FromSeconds(30), Token), "The log wasn't archived.");
        }
    }

    public async ValueTask DisposeAsync()
    {
        await RunAsync("pg_ctl", "stop", "--wait", "--mode=immediate", "--pgdata=" + Data);
        Directory.Delete(_root, recursive: true);
    }

    private async Task RunAsync(string tool, params string[] arguments)
    {
        // What the server itself writes goes to its log, and its output isn't waited for.
        using var process = Process.Start(new ProcessStartInfo(Path.Combine(_tools, tool), arguments) { RedirectStandardError = true, RedirectStandardOutput = true });
        var error = process.StandardError.ReadToEndAsync(Token);
        await process.StandardOutput.ReadToEndAsync(Token);
        await process.WaitForExitAsync(Token);
        Assert.True(process.ExitCode == 0, $"{tool} failed: {await error}");
    }
}
