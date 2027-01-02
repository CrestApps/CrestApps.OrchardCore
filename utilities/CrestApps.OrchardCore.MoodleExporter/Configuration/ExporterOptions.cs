using System.Globalization;
using CrestApps.OrchardCore.Learning.Moodle.SitePackages;

namespace CrestApps.OrchardCore.MoodleExporter.Configuration;

/// <summary>
/// What the person who runs the exporter typed.
/// </summary>
internal sealed record ExporterOptions
{
    /// <summary>
    /// The help.
    /// </summary>
    public const string Help = """
        moodle-exporter: writes the people, records, courses and files of a Moodle site into a package for 'Move from Moodle'.

        It only reads. Nothing in Moodle changes, except that Moodle's own backup command may note that it ran.

        Usage: moodle-exporter --moodle <folder> --output <folder> [options]

        What to read
          --moodle <folder>          The folder of Moodle, with config.php in it.
          --config <file>            The config.php, when it is somewhere else.
          --data <folder>            The moodledata folder, when config.php doesn't say or the files are a copy.
          --url <address>            The address of the site, when config.php computes it.
          --db-type <type>           mysql, mariadb or pgsql.
          --db-host <host>           The host of the database. Likewise --db-port, --db-socket, --db-name and --db-user.
          --db-prefix <prefix>       What the names of the tables begin with, such as mdl_.
                                     The password comes from config.php, from the variable MOODLE_DB_PASSWORD, or is asked for.

        What to leave out
          --courses <ids>            Only these courses, such as 12,15,40.
          --without-courses <ids>    All but these courses.
          --active-since <date>      Leaves out people who haven't been on the site since, with their records (2024-01-31).
          --no-files                 Leaves out what people handed in, attached or uploaded.

        What to add
          --passwords                Adds the hashes of the passwords, so people can keep them. Needs --encrypt.

        Courses
          --php <command>            The PHP that runs Moodle, when it isn't simply php, such as /opt/php8.3/bin/php.
                                     Run the exporter as the account of the web server: sudo -u www-data ./moodle-exporter …
          --pause <seconds>          Waits between two courses, for a site that is in use.
          --backups <folder>         Uses course backups (.mbz) from Moodle's pages instead of making them.
          --no-backups               Writes no courses, for a later package that only brings records up to date.

        The package
          --output <folder>          Where the package goes. A try that was stopped goes on when it is run again.
          --encrypt                  Encrypts the package. The passphrase comes from MOODLE_EXPORT_PASSPHRASE or is asked for.
          --volume-size <MB>         The largest size of a file of the package, from 1 to 1024. The usual is 1024.
          --after <manifest>         Makes a later package that has only the files an earlier one doesn't have.

        Running
          --preview                  Shows what would be exported, and stops.
          --yes                      Doesn't ask before it starts.
          --again                    Forgets a try that was stopped, and starts from the beginning.
          --help                     Shows this.
        """;

    private static readonly HashSet<string> _switches = new(StringComparer.Ordinal)
    {
        "--no-files", "--passwords", "--no-backups", "--encrypt", "--preview", "--yes", "--again", "--help",
    };

    private static readonly HashSet<string> _values = new(StringComparer.Ordinal)
    {
        "--moodle", "--config", "--data", "--url", "--db-type", "--db-host", "--db-port", "--db-socket", "--db-name", "--db-user", "--db-prefix",
        "--courses", "--without-courses", "--active-since", "--php", "--pause", "--backups", "--output", "--volume-size", "--after",
    };

    private readonly Dictionary<string, string> _given = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the folder of Moodle.
    /// </summary>
    public string Moodle => Get("--moodle");

    /// <summary>
    /// Gets the folder the package goes to.
    /// </summary>
    public string Output => Get("--output");

    /// <summary>
    /// Gets the manifest of the earlier package.
    /// </summary>
    public string After => Get("--after");

    /// <summary>
    /// Gets the folder with course backups made on Moodle's pages.
    /// </summary>
    public string Backups => Get("--backups");

    /// <summary>
    /// Gets the command that runs PHP.
    /// </summary>
    public string Php => Get("--php") ?? "php";

    /// <summary>
    /// Gets the only courses to export, or <see langword="null"/>.
    /// </summary>
    public IReadOnlyCollection<long> Courses { get; private init; }

    /// <summary>
    /// Gets the courses to leave out.
    /// </summary>
    public IReadOnlyCollection<long> WithoutCourses { get; private init; } = [];

    /// <summary>
    /// Gets since when a person must have been on the site.
    /// </summary>
    public DateTime? ActiveSinceUtc { get; private init; }

    /// <summary>
    /// Gets how long to wait between two courses.
    /// </summary>
    public TimeSpan Pause { get; private init; }

    /// <summary>
    /// Gets the largest size of a volume.
    /// </summary>
    public long VolumeSize { get; private init; } = SitePackageFormat.MaximumVolumeSize;

    /// <summary>
    /// Gets the port of the database, or 0.
    /// </summary>
    public uint DatabasePort { get; private init; }

    /// <summary>
    /// Reads what was typed.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The options.</returns>
    public static ExporterOptions Parse(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        var given = new Dictionary<string, string>(StringComparer.Ordinal);

        for (var index = 0; index < arguments.Count; index++)
        {
            var name = arguments[index];

            if (_switches.Contains(name))
            {
                given[name] = string.Empty;
            }
            else if (!_values.Contains(name))
            {
                throw new ExporterException($"'{name}' isn't an option. Use --help to see them.");
            }
            else if (index + 1 == arguments.Count || arguments[index + 1].StartsWith("--", StringComparison.Ordinal))
            {
                throw new ExporterException($"'{name}' needs a value.");
            }
            else
            {
                given[name] = arguments[++index];
            }
        }

        var options = new ExporterOptions
        {
            Courses = ReadIds(given, "--courses"),
            WithoutCourses = ReadIds(given, "--without-courses") ?? [],
            ActiveSinceUtc = ReadDate(given, "--active-since"),
            Pause = TimeSpan.FromSeconds(ReadNumber(given, "--pause", 0, 86_400) ?? 0),
            VolumeSize = (ReadNumber(given, "--volume-size", 1, 1024) ?? 1024) * 1024 * 1024,
            DatabasePort = (uint)(ReadNumber(given, "--db-port", 1, 65_535) ?? 0),
        };

        foreach (var (name, value) in given)
        {
            options._given[name] = value;
        }

        if (!options.Has("--help"))
        {
            options.Check();
        }

        return options;
    }

    /// <summary>
    /// Gets whether an option was given.
    /// </summary>
    /// <param name="name">The option.</param>
    /// <returns><see langword="true"/> when it was.</returns>
    public bool Has(string name)
        => _given.ContainsKey(name);

    /// <summary>
    /// Gets the value of an option.
    /// </summary>
    /// <param name="name">The option.</param>
    /// <returns>The value, or <see langword="null"/>.</returns>
    public string Get(string name)
        => _given.GetValueOrDefault(name);

    /// <summary>
    /// Gets what decides the content of the package. A try that was stopped goes on only with the same.
    /// </summary>
    /// <returns>The text.</returns>
    public string GetFingerprint()
        => string.Join('\n', _given
            .Where(option => option.Key is not ("--yes" or "--again" or "--pause" or "--php" or "--preview"))
            .OrderBy(option => option.Key, StringComparer.Ordinal)
            .Select(option => $"{option.Key} {option.Value}"));

    private void Check()
    {
        if (Output is null && !Has("--preview"))
        {
            throw new ExporterException("Say where the package goes with --output. Use --help to see all options.");
        }

        if (Has("--passwords") && !Has("--encrypt"))
        {
            throw new ExporterException("A package with passwords must be encrypted: add --encrypt.");
        }

        if (Has("--no-backups") && Backups is not null)
        {
            throw new ExporterException("Use either --backups or --no-backups.");
        }
    }

    private static List<long> ReadIds(Dictionary<string, string> given, string name)
    {
        if (!given.TryGetValue(name, out var value))
        {
            return null;
        }

        var ids = new List<long>();

        foreach (var part in value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            ids.Add(long.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                ? id
                : throw new ExporterException($"'{part}' isn't the id of a course. It is the number in the address of the course page."));
        }

        return ids;
    }

    private static DateTime? ReadDate(Dictionary<string, string> given, string name)
        => !given.TryGetValue(name, out var value) ? null
            : DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var date) ? date
            : throw new ExporterException($"'{value}' isn't a date such as 2024-01-31.");

    private static long? ReadNumber(Dictionary<string, string> given, string name, long least, long most)
        => !given.TryGetValue(name, out var value) ? null
            : long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= least && number <= most ? number
            : throw new ExporterException($"{name} needs a number from {least} to {most}.");
}
