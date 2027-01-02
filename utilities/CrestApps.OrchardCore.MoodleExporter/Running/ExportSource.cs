using CrestApps.OrchardCore.MoodleExporter.Configuration;
using CrestApps.OrchardCore.MoodleExporter.Database;
using CrestApps.OrchardCore.MoodleExporter.Files;

namespace CrestApps.OrchardCore.MoodleExporter.Running;

/// <summary>
/// Where a Moodle is: its database, its files and its address, from <c>config.php</c>, the options and the answers of the
/// person who runs the exporter.
/// </summary>
internal sealed class ExportSource
{
    /// <summary>
    /// Gets how to reach the database.
    /// </summary>
    public DatabaseSettings Database { get; private init; }

    /// <summary>
    /// Gets the files.
    /// </summary>
    public MoodleFileStore Files { get; private init; }

    /// <summary>
    /// Gets the address of the site.
    /// </summary>
    public string WwwRoot { get; private init; }

    /// <summary>
    /// Gets whether the passwords can't be checked without a secret of <c>config.php</c>.
    /// </summary>
    public bool HasPeppers { get; private init; }

    /// <summary>
    /// Finds out where everything is.
    /// </summary>
    /// <param name="options">The options.</param>
    /// <param name="console">Is asked for what nothing else says.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Where it is.</returns>
    public static async Task<ExportSource> ReadAsync(ExporterOptions options, IExporterConsole console, CancellationToken cancellationToken)
    {
        var config = await ReadConfigAsync(options, cancellationToken);
        var type = Find("--db-type", "dbtype", "the kind of database (mysql, mariadb or pgsql)");
        var isPostgreSql = type switch
        {
            "pgsql" => true,
            "mysql" or "mysqli" or "mariadb" or "auroramysql" => false,
            _ => throw new ExporterException($"The database '{type}' isn't supported. The exporter reads MySQL, MariaDB and PostgreSQL."),
        };
        var socket = options.Get("--db-socket") ?? (config.Get("dbsocket") is { } path && path.StartsWith('/') ? path : null);
        var port = options.DatabasePort > 0 ? options.DatabasePort : uint.TryParse(config.Get("dbport"), out var number) ? number : 0;
        var host = socket is null ? Find("--db-host", "dbhost", "the host of the database") : null;
        var database = new DatabaseSettings
        {
            IsPostgreSql = isPostgreSql,
            Socket = socket,
            Host = host,
            Port = port,
            Name = Find("--db-name", "dbname", "the name of the database"),
            User = Find("--db-user", "dbuser", "the account of the database"),
            Prefix = options.Get("--db-prefix") ?? config.Get("prefix") ?? Find("--db-prefix", "prefix", "what the names of the tables begin with (often mdl_)"),
            Password = Environment.GetEnvironmentVariable("MOODLE_DB_PASSWORD") ?? config.Get("dbpass") ?? Ask(console, "MOODLE_DB_PASSWORD", "the password of the database", isSecret: true),
        };

        var files = options.Get("--data") is { } data ? Path.Combine(data, "filedir")
            : config.Get("filedir") ?? Path.Combine(Find("--data", "dataroot", "the moodledata folder"), "filedir");

        if (!options.Has("--no-files") && !Directory.Exists(files))
        {
            throw new ExporterException($"The folder {files} isn't there or can't be read. Give the moodledata folder with --data, or leave the files out with --no-files.");
        }

        return new ExportSource
        {
            Database = database,
            Files = new MoodleFileStore(files),
            WwwRoot = Find("--url", "wwwroot", "the address of the site (https://…)").TrimEnd('/'),
            HasPeppers = config.HasPeppers,
        };

        string Find(string option, string setting, string what)
            => options.Get(option) ?? (config.Get(setting) is { Length: > 0 } value ? value : Ask(console, option, what, isSecret: false));
    }

    private static async Task<MoodleConfig> ReadConfigAsync(ExporterOptions options, CancellationToken cancellationToken)
    {
        var path = options.Get("--config") ?? (options.Moodle is null ? null : Path.Combine(options.Moodle, "config.php"));

        if (path is null)
        {
            return MoodleConfig.Read(string.Empty);
        }

        try
        {
            return MoodleConfig.Read(await File.ReadAllTextAsync(path, cancellationToken));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new ExporterException($"{path} can't be read: {exception.Message}");
        }
    }

    private static string Ask(IExporterConsole console, string option, string what, bool isSecret)
    {
        var answer = console.CanAsk ? console.Ask($"Type {what}:", isSecret) : null;

        return string.IsNullOrEmpty(answer) && !isSecret
            ? throw new ExporterException($"Nothing says {what}. Give it with {option}.")
            : answer ?? throw new ExporterException($"Nothing says {what}. Give it with the variable {option}.");
    }
}
