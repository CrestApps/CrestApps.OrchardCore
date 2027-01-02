using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Npgsql;

namespace CrestApps.OrchardCore.SiteBackups.Core.Providers;

/// <summary>
/// Finds and runs the client tools of PostgreSQL. <c>pg_dump</c> refuses a server that is newer than itself, so a server
/// that hosts sites on several versions has the tools of each.
/// </summary>
public sealed partial class PostgreSqlTools
{
    /// <summary>
    /// The tool that copies a database.
    /// </summary>
    public const string Dump = "pg_dump";

    /// <summary>
    /// The tool that brings a copy back.
    /// </summary>
    public const string Restore = "pg_restore";

    private const int MaxErrorLength = 2_000;

    private readonly ConcurrentDictionary<string, int> _versions = new(StringComparer.Ordinal);
    private readonly SiteBackupsOptions _options;

    /// <summary>
    /// Initializes a new instance of the <see cref="PostgreSqlTools"/> class.
    /// </summary>
    /// <param name="options">The host's configuration.</param>
    public PostgreSqlTools(IOptions<SiteBackupsOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _options = options.Value;
    }

    /// <summary>
    /// Finds the oldest tool that is new enough, which is the one closest to the server.
    /// </summary>
    /// <param name="name">The tool.</param>
    /// <param name="major">The oldest major version that will do.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The tool.</returns>
    /// <exception cref="SiteBackupException">There is none.</exception>
    public async Task<PostgreSqlTool> FindAsync(string name, int major, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        PostgreSqlTool best = null;

        foreach (var file in ListFolders().Select(folder => Path.Combine(folder, OperatingSystem.IsWindows() ? name + ".exe" : name)).Where(File.Exists).Distinct(StringComparer.Ordinal))
        {
            var version = await GetVersionAsync(file, cancellationToken);

            if (version >= major && (best is null || version < best.Major))
            {
                best = new PostgreSqlTool(file, version);
            }
        }

        return best ?? throw new SiteBackupException(
            SiteBackupErrors.NoDatabaseTools,
            string.Create(CultureInfo.InvariantCulture, $"There is no {name} of PostgreSQL {major} or later on this server."));
    }

    /// <summary>
    /// Runs a tool against a database. The password is handed over in the environment of the process, never in its
    /// arguments, which other users of the server can see.
    /// </summary>
    /// <param name="tool">The tool.</param>
    /// <param name="arguments">The arguments.</param>
    /// <param name="connectionString">The database, or <see langword="null"/> for a tool that connects to none.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests. It ends the process.</param>
    /// <returns>A task that ends when the tool succeeded.</returns>
    public static async Task RunAsync(PostgreSqlTool tool, IEnumerable<string> arguments, string connectionString, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tool);
        ArgumentNullException.ThrowIfNull(arguments);

        var start = CreateStart(tool.FilePath, arguments);
        Connect(start.Environment, new NpgsqlConnectionStringBuilder(connectionString ?? string.Empty));

        var (exitCode, error) = await RunAsync(start, cancellationToken);

        if (exitCode == 0)
        {
            return;
        }

        throw new SiteBackupException(
            error.Contains("No space left on device", StringComparison.OrdinalIgnoreCase) ? SiteBackupErrors.DiskFull : SiteBackupErrors.DatabaseUnavailable,
            string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(tool.FilePath)} ended with {exitCode}: {error}"));
    }

    private static async Task<(int ExitCode, string Error)> RunAsync(ProcessStartInfo start, CancellationToken cancellationToken)
    {
        using var process = new Process { StartInfo = start };
        var error = new StringBuilder();
        process.ErrorDataReceived += (_, line) =>
        {
            lock (error)
            {
                if (line.Data is not null && error.Length < MaxErrorLength)
                {
                    error.AppendLine(line.Data);
                }
            }
        };
        process.Start();
        process.BeginErrorReadLine();

        try
        {
            await process.StandardOutput.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None);

            throw;
        }

        lock (error)
        {
            return (process.ExitCode, error.ToString().Trim());
        }
    }

    private async Task<int> GetVersionAsync(string file, CancellationToken cancellationToken)
    {
        if (_versions.TryGetValue(file, out var known))
        {
            return known;
        }

        using var process = Process.Start(CreateStart(file, ["--version"]));
        var text = await process.StandardOutput.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);

        // Such as: pg_dump (PostgreSQL) 17.2 (Debian 17.2-1)
        var version = process.ExitCode == 0 && VersionRegex().Match(text) is { Success: true } match
            ? int.Parse(match.Groups[1].ValueSpan, CultureInfo.InvariantCulture)
            : 0;
        _versions[file] = version;

        return version;
    }

    private IEnumerable<string> ListFolders()
        => (_options.PostgreSqlToolsFolders ?? [])
            .Concat(ListVersions("/usr/lib/postgresql", "*", "bin"))
            .Concat(ListVersions("/usr", "pgsql-*", "bin"))
            .Concat(OperatingSystem.IsWindows()
                ? ListVersions(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PostgreSQL"), "*", "bin")
                : [])
            .Concat((Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            .Where(Path.IsPathFullyQualified);

    private static IEnumerable<string> ListVersions(string folder, string pattern, string tools)
        => Directory.Exists(folder)
            ? Directory.EnumerateDirectories(folder, pattern).Select(version => Path.Combine(version, tools))
            : [];

    private static ProcessStartInfo CreateStart(string file, IEnumerable<string> arguments)
    {
        var start = new ProcessStartInfo(file)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        return start;
    }

    private static void Connect(IDictionary<string, string> environment, NpgsqlConnectionStringBuilder connection)
    {
        // What the environment of the host says about another server must not reach the tool.
        foreach (var name in environment.Keys.Where(name => name.StartsWith("PG", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            environment.Remove(name);
        }

        environment["PGHOST"] = connection.Host;
        environment["PGPORT"] = connection.Port.ToString(CultureInfo.InvariantCulture);
        environment["PGDATABASE"] = connection.Database;
        environment["PGCONNECT_TIMEOUT"] = "30";
        environment["PGAPPNAME"] = "CrestApps site backup";
        environment["PGSSLMODE"] = connection.SslMode switch
        {
            SslMode.Disable => "disable",
            SslMode.Allow => "allow",
            SslMode.Require => "require",
            SslMode.VerifyCA => "verify-ca",
            SslMode.VerifyFull => "verify-full",
            _ => "prefer",
        };

        Set("PGUSER", connection.Username);
        Set("PGPASSWORD", connection.Password);
        Set("PGPASSFILE", connection.Passfile);
        Set("PGSSLROOTCERT", connection.RootCertificate);
        Set("PGSSLCERT", connection.SslCertificate);
        Set("PGSSLKEY", connection.SslKey);

        void Set(string name, string value)
        {
            if (!string.IsNullOrEmpty(value))
            {
                environment[name] = value;
            }
        }
    }

    [GeneratedRegex(@"\)\s+(\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex VersionRegex();
}
