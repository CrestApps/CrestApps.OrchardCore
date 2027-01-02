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
            Compares two commits of this repository and writes one row for each module.
        inventory --to <commit> --check <file>
            Fails when the page has no row for a module of the commit.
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

        if (!TryParse(arguments, out var options) || !options.TryGetValue("to", out var to))
        {
            output.WriteLine(Usage);

            return 2;
        }

        var repository = new GitRepository(directory);
        var after = SideInventoryReader.Read(new GitSourceTree(repository, to));

        if (options.TryGetValue("check", out var pagePath))
        {
            return Check(File.ReadAllText(Path.Combine(directory, pagePath)), after, output);
        }

        if (!options.TryGetValue("from", out var from))
        {
            output.WriteLine(Usage);

            return 2;
        }

        var before = SideInventoryReader.Read(new GitSourceTree(repository, from));
        var changedPaths = repository.Run("diff", "--name-only", "-z", "--no-renames", from, to, "--", "src").Split('\0', StringSplitOptions.RemoveEmptyEntries);
        var rows = InventoryComparer.Compare(before, after, changedPaths);
        var page = InventoryPage.Write(
            options.GetValueOrDefault("title") ?? $"What changed from {from} to {to}",
            Describe(repository, from),
            Describe(repository, to),
            rows,
            InventoryComparer.FindGone(before, after),
            options.ContainsKey("only-changed"));

        if (options.TryGetValue("json", out var jsonPath))
        {
            File.WriteAllText(Path.Combine(directory, jsonPath), JsonSerializer.Serialize(rows, _jsonOptions) + "\n");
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

    private static int Check(
        string page,
        SideInventory side,
        TextWriter output)
    {
        var missing = InventoryPage.FindMissingModules(page, side);

        foreach (var name in missing)
        {
            output.WriteLine($"No row for {name}.");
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
            else if (withValue.Contains(name) && i + 1 < arguments.Length)
            {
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
