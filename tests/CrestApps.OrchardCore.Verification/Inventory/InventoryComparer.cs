namespace CrestApps.OrchardCore.Verification.Inventory;

/// <summary>
/// Makes the inventory of what changed between two sides.
/// </summary>
internal static class InventoryComparer
{
    /// <summary>
    /// Compares two sides.
    /// </summary>
    /// <param name="before">The older side.</param>
    /// <param name="after">The newer side.</param>
    /// <param name="changedPaths">The files that differ.</param>
    public static IReadOnlyList<InventoryRow> Compare(
        SideInventory before,
        SideInventory after,
        IEnumerable<string> changedPaths)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        ArgumentNullException.ThrowIfNull(changedPaths);

        return Compare(before.Modules, after.Modules, before, after, changedPaths);
    }

    /// <summary>
    /// Compares the projects of two sides that belong to no module.
    /// </summary>
    /// <param name="before">The older side.</param>
    /// <param name="after">The newer side.</param>
    /// <param name="changedPaths">The files that differ.</param>
    public static IReadOnlyList<InventoryRow> CompareLibraries(
        SideInventory before,
        SideInventory after,
        IEnumerable<string> changedPaths)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        ArgumentNullException.ThrowIfNull(changedPaths);

        return Compare(before.Libraries, after.Libraries, before, after, changedPaths);
    }

    /// <summary>
    /// Lists what the older side has and no module or library of the newer one does. A name that only moved to another
    /// module isn't gone for a site or a recipe.
    /// </summary>
    /// <param name="before">The older side.</param>
    /// <param name="after">The newer side.</param>
    public static GoneNames FindGone(
        SideInventory before,
        SideInventory after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);

        return new GoneNames(
            Gone(side => side.Modules.Values.SelectMany(module => module.Features).Select(feature => feature.Id)),
            Gone(side => Projects(side).SelectMany(project => project.Migrations).Select(migration => migration.ClassName)),
            Gone(side => Projects(side).SelectMany(project => project.RecipeSteps)),
            Gone(side => Projects(side).SelectMany(project => project.Permissions)));

        static IEnumerable<ModuleEntry> Projects(SideInventory side) => side.Modules.Values.Concat(side.Libraries.Values);

        IReadOnlyList<string> Gone(Func<SideInventory, IEnumerable<string>> names) => NameChanges.Between(names(before), names(after)).Removed;
    }

    private static List<InventoryRow> Compare(
        IReadOnlyDictionary<string, ModuleEntry> old,
        IReadOnlyDictionary<string, ModuleEntry> current,
        SideInventory before,
        SideInventory after,
        IEnumerable<string> changedPaths)
    {
        var modules = before.Modules.Keys.Union(after.Modules.Keys).ToHashSet(StringComparer.Ordinal);
        var changed = changedPaths
            .Select(path => path.Split('/'))
            .Where(parts => parts.Length > 3 && parts[0] == "src")
            .Select(parts => ModuleNames.Owner(parts[2], modules) ?? parts[2])
            .ToHashSet(StringComparer.Ordinal);

        // A site keeps the version of a migration by the name of its class, whichever project holds it.
        var migrations = before.Modules.Values.Concat(before.Libraries.Values)
            .SelectMany(project => project.Migrations)
            .ToLookup(migration => migration.ClassName, StringComparer.Ordinal);

        return [.. old.Keys.Union(current.Keys).Order(StringComparer.Ordinal).Select(name => Compare(
            old.GetValueOrDefault(name),
            current.GetValueOrDefault(name),
            changed.Contains(name),
            migrations))];
    }

    private static InventoryRow Compare(
        ModuleEntry before,
        ModuleEntry after,
        bool isChanged,
        ILookup<string, MigrationEntry> oldMigrations)
    {
        var old = before ?? new ModuleEntry { Name = after.Name };
        var current = after ?? new ModuleEntry { Name = before.Name };

        return new InventoryRow
        {
            State = (before, after) switch
            {
                (null, _) => ModuleState.New,
                (_, null) => ModuleState.Gone,
                _ when isChanged => ModuleState.Changed,
                _ => ModuleState.Same,
            },
            Module = after ?? before,
            Features = NameChanges.Between(old.Features.Select(feature => feature.Id), current.Features.Select(feature => feature.Id)),
            Migrations = NameChanges.Between(old.Migrations.Select(migration => migration.ClassName), current.Migrations.Select(migration => migration.ClassName)),
            AddedUpdateSteps = AddedUpdateSteps(oldMigrations, current),
            RecipeSteps = NameChanges.Between(old.RecipeSteps, current.RecipeSteps),
            Permissions = NameChanges.Between(old.Permissions, current.Permissions),
            PublicTypes = NameChanges.Between(old.PublicTypes, current.PublicTypes),
        };
    }

    private static Dictionary<string, IReadOnlyList<int>> AddedUpdateSteps(
        ILookup<string, MigrationEntry> before,
        ModuleEntry after)
    {
        var added = new Dictionary<string, IReadOnlyList<int>>(StringComparer.Ordinal);

        foreach (var migration in after.Migrations)
        {
            if (before[migration.ClassName].FirstOrDefault() is not { } earlier)
            {
                continue;
            }

            int[] steps = [.. migration.UpdateSteps.Except(earlier.UpdateSteps)];

            if (steps.Length > 0)
            {
                added[migration.ClassName] = steps;
            }
        }

        return added;
    }
}
