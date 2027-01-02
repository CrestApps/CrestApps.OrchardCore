using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.Verification.Inventory;

/// <summary>
/// Writes an inventory as a Markdown page, and checks that a page has a row for every module, feature and migration class.
/// </summary>
internal static partial class InventoryPage
{
    private const string NamePrefix = "CrestApps.OrchardCore.";

    /// <summary>
    /// Writes the page.
    /// </summary>
    /// <param name="title">The heading.</param>
    /// <param name="from">The older side, as a person names it.</param>
    /// <param name="to">The newer side, as a person names it.</param>
    /// <param name="rows">The modules.</param>
    /// <param name="libraries">The projects that belong to no module.</param>
    /// <param name="gone">What the older side has and the newer one doesn't.</param>
    /// <param name="onlyChanged">Whether modules that are the same on both sides are left out.</param>
    public static string Write(
        string title,
        string from,
        string to,
        IReadOnlyList<InventoryRow> rows,
        IReadOnlyList<InventoryRow> libraries,
        GoneNames gone,
        bool onlyChanged = false)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(libraries);
        ArgumentNullException.ThrowIfNull(gone);

        var page = new StringBuilder();
        page.Append(CultureInfo.InvariantCulture, $"# {title}\n\n");
        page.Append(CultureInfo.InvariantCulture, $"Generated from the source of {from} and of {to} by `CrestApps.OrchardCore.Verification inventory`. Don't edit it by hand.\n\n");
        page.Append("A row says what a module declares and which kinds of test name it. A test that uses only a module's Abstractions or Core library doesn't name the module. A test that names a module doesn't prove it, so the last column says what is missing.\n\n");

        WriteTotals(page, rows, libraries);
        WriteGone(page, gone);

        page.Append("## Modules\n\n");
        WriteProjects(page, "Module", rows, onlyChanged);

        page.Append("\n## Projects that belong to no module\n\n");
        page.Append("Shared libraries and hosts. A change in a shared library reaches every module that uses it.\n\n");
        WriteProjects(page, "Project", libraries, onlyChanged);

        InventoryRow[] all = [.. rows, .. libraries];
        WriteFeatures(page, all, onlyChanged);
        WriteMigrations(page, all, onlyChanged);

        return page.ToString();
    }

    /// <summary>
    /// Lists the modules, libraries of no module, features and migration classes of a side that a page has no row for. A row that says something
    /// is gone doesn't count.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="side">The side.</param>
    public static IReadOnlyList<string> FindMissing(
        string page,
        SideInventory side)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(side);

        var projects = NamesOf(ProjectRow());
        var members = NamesOf(MemberRow());
        ModuleEntry[] all = [.. side.Modules.Values, .. side.Libraries.Values];

        return
        [
            .. Missing("module", side.Modules.Keys.Where(name => !projects.Contains(Short(name)))),
            .. Missing("library", side.Libraries.Keys.Where(name => !projects.Contains(Short(name)))),
            .. Missing("feature", all.SelectMany(project => project.Features).Select(feature => feature.Id).Where(id => !members.Contains(id))),
            .. Missing("migration class", all.SelectMany(project => project.Migrations).Select(migration => migration.ClassName).Where(name => !members.Contains(name))),
        ];

        HashSet<string> NamesOf(Regex row) => row.Matches(page).Select(match => match.Groups["name"].Value).ToHashSet(StringComparer.Ordinal);

        static IEnumerable<string> Missing(string kind, IEnumerable<string> names) => names.Order(StringComparer.Ordinal).Select(name => $"{kind} {name}");
    }

    private static void WriteProjects(
        StringBuilder page,
        string kind,
        IReadOnlyList<InventoryRow> rows,
        bool onlyChanged)
    {
        page.Append(CultureInfo.InvariantCulture, $"| {kind} | State | Features | Migration classes | Steps for an existing site | Recipe steps | Permissions | Public types | Named by tests | Not proven |\n");
        page.Append("| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |\n");

        foreach (var row in rows.Where(row => !onlyChanged || row.State != ModuleState.Same))
        {
            var module = row.Module;
            var cells = new[]
            {
                Short(module.Name),
                row.State.ToString(),
                Count(module.Features.Count, row.Features, row.State),
                Count(module.Migrations.Count, row.Migrations, row.State),
                row.AddedUpdateSteps.Sum(migration => migration.Value.Count).ToString(CultureInfo.InvariantCulture),
                Count(module.RecipeSteps.Count, row.RecipeSteps, row.State),
                Count(module.Permissions.Count, row.Permissions, row.State),
                Count(module.PublicTypes.Count, row.PublicTypes, row.State),
                module.NamedBy.Count == 0
                    ? "None"
                    : string.Join(", ", module.NamedBy),
                row.NotProven ?? (row.State == ModuleState.Same
                    ? "Not changed"
                    : "-"),
            };

            page.Append(CultureInfo.InvariantCulture, $"| {string.Join(" | ", cells)} |\n");
        }
    }

    private static void WriteFeatures(
        StringBuilder page,
        IReadOnlyList<InventoryRow> rows,
        bool onlyChanged)
    {
        page.Append("\n## Features\n\n| Feature | Module | State |\n| --- | --- | --- |\n");

        WriteMembers(
            page,
            rows,
            row => row.Module.Features.Select(feature => (feature.Id, string.Empty)),
            row => row.Features,
            onlyChanged);
    }

    private static void WriteMigrations(
        StringBuilder page,
        IReadOnlyList<InventoryRow> rows,
        bool onlyChanged)
    {
        page.Append("\n## Migration classes\n\nThe last version is the one a site has after every step. \"Steps for an existing site\" start at these versions and run only on a site of the older side.\n\n");
        page.Append("| Class | Module | State | Last version | Steps for an existing site |\n| --- | --- | --- | --- | --- |\n");

        WriteMembers(
            page,
            rows,
            row => row.Module.Migrations.Select(migration =>
            {
                var steps = row.AddedUpdateSteps.GetValueOrDefault(migration.ClassName) ?? [];
                var text = steps.Count == 0
                    ? "-"
                    : string.Join(", ", steps);

                return (migration.ClassName, string.Create(CultureInfo.InvariantCulture, $" {migration.LastVersion} | {text} |"));
            }),
            row => row.Migrations,
            onlyChanged,
            " - | - |");
    }

    private static void WriteMembers(
        StringBuilder page,
        IReadOnlyList<InventoryRow> rows,
        Func<InventoryRow, IEnumerable<(string Name, string Cells)>> members,
        Func<InventoryRow, NameChanges> changes,
        bool onlyChanged,
        string goneCells = "")
    {
        var lines = new List<(string Name, string Line)>();

        foreach (var row in rows)
        {
            var module = Short(row.Module.Name);
            var added = changes(row).Added.ToHashSet(StringComparer.Ordinal);

            // A module that is gone still lists what it had, and all of that is in "Removed" too.
            foreach (var (name, cells) in row.State == ModuleState.Gone ? [] : members(row))
            {
                var isNew = added.Contains(name);

                if (isNew || !onlyChanged || cells.Length > 0 && !cells.EndsWith(" - |", StringComparison.Ordinal))
                {
                    lines.Add((name, $"| `{name}` | {module} | {(isNew ? "New" : "Same")} |{cells}\n"));
                }
            }

            lines.AddRange(changes(row).Removed.Select(name => (name, $"| `{name}` | {module} | Gone |{goneCells}\n")));
        }

        foreach (var (_, line) in lines.OrderBy(line => line.Name, StringComparer.Ordinal).ThenBy(line => line.Line, StringComparer.Ordinal))
        {
            page.Append(line);
        }
    }

    private static void WriteTotals(
        StringBuilder page,
        IReadOnlyList<InventoryRow> rows,
        IReadOnlyList<InventoryRow> libraries)
    {
        var present = rows.Where(row => row.State != ModuleState.Gone).ToList();
        var all = present.Concat(libraries.Where(row => row.State != ModuleState.Gone)).ToList();

        page.Append("| Measure | Count |\n| --- | --- |\n");

        foreach (var state in Enum.GetValues<ModuleState>())
        {
            Total($"Modules and themes: {state.ToString().ToLowerInvariant()}", rows.Count(row => row.State == state));
        }

        Total("Features", present.Sum(row => row.Module.Features.Count));
        Total("Migration classes", all.Sum(row => row.Module.Migrations.Count));
        Total("Migration classes added to projects that both sides have", all.Where(row => row.State == ModuleState.Changed).Sum(row => row.Migrations.Added.Count));
        Total("Migration steps only an existing site runs", all.Sum(row => row.AddedUpdateSteps.Sum(migration => migration.Value.Count)));
        Total("Recipe steps", all.Sum(row => row.Module.RecipeSteps.Count));
        Total("Permissions, by name", all.SelectMany(row => row.Module.Permissions).Distinct(StringComparer.Ordinal).Count());
        Total("Projects of no module that changed or are new", libraries.Count(row => row.State is ModuleState.Changed or ModuleState.New));
        Total("Modules no test on a site names", present.Count(row => row.Module.NamedBy.All(kind => kind == TestKind.Unit)));
        page.Append('\n');

        void Total(string name, int count) => page.Append(CultureInfo.InvariantCulture, $"| {name} | {count} |\n");
    }

    private static void WriteGone(
        StringBuilder page,
        GoneNames gone)
    {
        page.Append("## What the older side has and the newer one doesn't\n\n");

        Names("Features", gone.Features);
        Names("Migration classes", gone.Migrations);
        Names("Recipe steps", gone.RecipeSteps);
        Names("Permissions", gone.Permissions);
        page.Append('\n');

        void Names(string title, IReadOnlyList<string> names)
        {
            var list = names.Count == 0
                ? "none"
                : string.Join(", ", names.Select(name => $"`{name}`"));

            page.Append(CultureInfo.InvariantCulture, $"- {title}: {list}\n");
        }
    }

    private static string Count(
        int total,
        NameChanges changes,
        ModuleState state)
    {
        var text = total.ToString(CultureInfo.InvariantCulture);

        if (state != ModuleState.Changed || (changes.Added.Count == 0 && changes.Removed.Count == 0))
        {
            return text;
        }

        return string.Create(CultureInfo.InvariantCulture, $"{text} (+{changes.Added.Count}, -{changes.Removed.Count})");
    }

    private static string Short(string name)
    {
        return name.StartsWith(NamePrefix, StringComparison.Ordinal)
            ? name.Substring(NamePrefix.Length)
            : name;
    }

    [GeneratedRegex(@"^\| (?<name>[\w.]+) \| (New|Changed|Same) \|", RegexOptions.Multiline)]
    private static partial Regex ProjectRow();

    [GeneratedRegex(@"^\| `(?<name>[^`]+)` \| [\w.]+ \| (New|Same) \|", RegexOptions.Multiline)]
    private static partial Regex MemberRow();
}
