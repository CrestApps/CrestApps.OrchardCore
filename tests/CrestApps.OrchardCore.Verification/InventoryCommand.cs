using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Verification.Inventory;

namespace CrestApps.OrchardCore.Verification;

/// <summary>
/// The <c>inventory</c> command: what changed between two commits, one row for each module.
/// </summary>
internal static class InventoryCommand
{
    /// <summary>
    /// How to call the command.
    /// </summary>
    public const string Usage = """
        inventory --from <commit> --to <commit> [--markdown <file>] [--json <file>] [--title <text>] [--only-changed]
            Compares two commits of this repository and writes one row for each module, feature and migration class.
        inventory --to <commit> --check <file>
            Fails when the page has no row for a module, a library of no module, a feature or a migration class of the
            commit. It takes no other option.

        Exit codes: 0 done, 1 a row is missing, 2 the command could not run.
        """;

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>
    /// Runs the command and returns the exit code.
    /// </summary>
    /// <param name="arguments">The arguments after the name of the command.</param>
    /// <param name="directory">A folder inside the checkout.</param>
    /// <param name="output">Where to write the result.</param>
    public static int Run(
        string[] arguments,
        string directory,
        TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(output);

        if (!TryParse(arguments, out var options) ||
            !options.TryGetValue("to", out var to) ||
            options.ContainsKey("check") == options.ContainsKey("from") ||
            (options.ContainsKey("check") && options.Count > 2))
        {
            output.WriteLine(Usage);

            return 2;
        }

        try
        {
            return Run(options, to, directory, output);
        }
        catch (Exception exception) when (exception is AggregateException or InvalidOperationException or ArgumentException or OverflowException or IOException or UnauthorizedAccessException or Win32Exception)
        {
            output.WriteLine(exception.Message);

            return 2;
        }
    }

    private static int Run(
        Dictionary<string, string> options,
        string to,
        string directory,
        TextWriter output)
    {
        var repository = new GitRepository(directory);
        var after = Read(repository, to);

        if (options.TryGetValue("check", out var pagePath))
        {
            return Check(File.ReadAllText(Path.Combine(directory, pagePath)), after, output);
        }

        var from = options["from"];
        var before = Read(repository, from);
        var changedPaths = repository.Run("diff", "--name-only", "-z", "--no-renames", from, to, "--", "src").Split('\0', StringSplitOptions.RemoveEmptyEntries);
        var rows = InventoryComparer.Compare(before, after, changedPaths);
        var libraries = InventoryComparer.CompareLibraries(before, after, changedPaths);
        var page = InventoryPage.Write(
            options.GetValueOrDefault("title") ?? $"What changed from {from} to {to}",
            Describe(repository, from),
            Describe(repository, to),
            rows,
            libraries,
            InventoryComparer.FindGone(before, after),
            options.ContainsKey("only-changed"));

        if (options.TryGetValue("json", out var jsonPath))
        {
            File.WriteAllText(Path.Combine(directory, jsonPath), JsonSerializer.Serialize(new { Modules = rows, Libraries = libraries }, _jsonOptions) + "\n");
        }

        if (options.TryGetValue("markdown", out var markdownPath))
        {
            File.WriteAllText(Path.Combine(directory, markdownPath), page);
        }
        else
        {
            output.Write(page);
        }

        return 0;
    }

    private static SideInventory Read(
        GitRepository repository,
        string commit)
    {
        var side = SideInventoryReader.Read(new GitSourceTree(repository, commit));

        // An empty side would pass every check.
        return side.Modules.Count > 0
            ? side
            : throw new InvalidOperationException($"'{commit}' has no module under src/Modules or src/Themes.");
    }

    private static int Check(
        string page,
        SideInventory side,
        TextWriter output)
    {
        var missing = InventoryPage.FindMissing(page, side);

        foreach (var name in missing)
        {
            output.WriteLine($"No row for the {name}.");
        }

        return missing.Count == 0
            ? 0
            : 1;
    }

    private static string Describe(
        GitRepository repository,
        string commit)
    {
        var id = repository.Run("rev-parse", "--short=10", $"{commit}^{{commit}}").Trim();

        return id.StartsWith(commit, StringComparison.Ordinal) || commit.StartsWith(id, StringComparison.Ordinal)
            ? $"`{id}`"
            : $"`{commit}` (`{id}`)";
    }

    private static bool TryParse(
        string[] arguments,
        out Dictionary<string, string> options)
    {
        options = new Dictionary<string, string>(StringComparer.Ordinal);
        string[] withValue = ["from", "to", "markdown", "json", "title", "check"];

        for (var i = 0; i < arguments.Length; i++)
        {
            var name = arguments[i].StartsWith("--", StringComparison.Ordinal)
                ? arguments[i].Substring(2)
                : string.Empty;

            if (name == "only-changed")
            {
                options[name] = string.Empty;
            }
            else if (withValue.Contains(name) && i + 1 < arguments.Length && !arguments[i + 1].StartsWith('-'))
            {
                // No value begins with a dash, so git never takes a commit for an option.
                i++;
                options[name] = arguments[i];
            }
            else
            {
                return false;
            }
        }

        return true;
    }
}
