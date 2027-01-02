using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.Verification.Inventory;

/// <summary>
/// Writes an inventory as a Markdown page, and checks that a page has a row for every module.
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
    /// <param name="rows">The inventory.</param>
    /// <param name="gone">What the older side has and the newer one doesn't.</param>
    /// <param name="onlyChanged">Whether modules that are the same on both sides are left out.</param>
    public static string Write(
        string title,
        string from,
        string to,
        IReadOnlyList<InventoryRow> rows,
        GoneNames gone,
        bool onlyChanged = false)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(gone);

        var page = new StringBuilder();
        page.Append(CultureInfo.InvariantCulture, $"# {title}\n\n");
        page.Append(CultureInfo.InvariantCulture, $"Generated from the source of {from} and of {to} by `CrestApps.OrchardCore.Verification inventory`. Don't edit it by hand.\n\n");
        page.Append("A row says what a module declares and which kinds of test name it. A test that names a module doesn't prove it, so the last column says what is missing.\n\n");

        WriteTotals(page, rows);
        WriteGone(page, gone);

        page.Append("## Modules\n\n");
        page.Append("| Module | State | Features | Migration classes | Steps for an existing site | Recipe steps | Permissions | Public types | Named by tests | Not proven |\n");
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
                row.AddedUpdateSteps.Count.ToString(CultureInfo.InvariantCulture),
                Count(module.RecipeSteps.Count, row.RecipeSteps, row.State),
                Count(module.Permissions.Count, row.Permissions, row.State),
                Count(module.PublicTypes.Count, row.PublicTypes, row.State),
                module.NamedBy.Count == 0
                    ? "None"
                    : string.Join(", ", module.NamedBy),
                row.NotProven ?? "-",
            };

            page.Append(CultureInfo.InvariantCulture, $"| {string.Join(" | ", cells)} |\n");
        }

        return page.ToString();
    }

    /// <summary>
    /// Lists the modules of a side that a page has no row for.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="side">The side.</param>
    public static IReadOnlyList<string> FindMissingModules(
        string page,
        SideInventory side)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(side);

        var rows = ModuleRow().Matches(page).Select(match => match.Groups["name"].Value).ToHashSet(StringComparer.Ordinal);

        return [.. side.Modules.Keys.Where(name => !rows.Contains(Short(name))).Order(StringComparer.Ordinal)];
    }

    private static void WriteTotals(
        StringBuilder page,
        IReadOnlyList<InventoryRow> rows)
    {
        var present = rows.Where(row => row.State != ModuleState.Gone).ToList();

        page.Append("| Measure | Count |\n| --- | --- |\n");

        foreach (var state in Enum.GetValues<ModuleState>())
        {
            Total($"Modules and themes: {state.ToString().ToLowerInvariant()}", rows.Count(row => row.State == state));
        }

        Total("Features", present.Sum(row => row.Module.Features.Count));
        Total("Migration classes", present.Sum(row => row.Module.Migrations.Count));
        Total("Migration steps only an existing site runs", present.Sum(row => row.AddedUpdateSteps.Count));
        Total("Recipe steps", present.Sum(row => row.Module.RecipeSteps.Count));
        Total("Permissions", present.Sum(row => row.Module.Permissions.Count));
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

    [GeneratedRegex(@"^\| (?<name>[\w.]+) \| (New|Changed|Same|Gone) \|", RegexOptions.Multiline)]
    private static partial Regex ModuleRow();
}
