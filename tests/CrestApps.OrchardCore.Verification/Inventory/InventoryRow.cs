namespace CrestApps.OrchardCore.Verification.Inventory;

/// <summary>
/// One module in the inventory of a change.
/// </summary>
internal sealed class InventoryRow
{
    /// <summary>
    /// Gets what happened to the module.
    /// </summary>
    public required ModuleState State { get; init; }

    /// <summary>
    /// Gets what the module declares, on the newer side unless it is gone there.
    /// </summary>
    public required ModuleEntry Module { get; init; }

    /// <summary>
    /// Gets the features that differ, by ID.
    /// </summary>
    public required NameChanges Features { get; init; }

    /// <summary>
    /// Gets the migration classes that differ, by full name.
    /// </summary>
    public required NameChanges Migrations { get; init; }

    /// <summary>
    /// Gets the versions that steps added to migration classes of both sides start from, by the full name of the class.
    /// Only a site of the older side runs them.
    /// </summary>
    public required IReadOnlyDictionary<string, IReadOnlyList<int>> AddedUpdateSteps { get; init; }

    /// <summary>
    /// Gets the recipe steps that differ.
    /// </summary>
    public required NameChanges RecipeSteps { get; init; }

    /// <summary>
    /// Gets the permissions that differ.
    /// </summary>
    public required NameChanges Permissions { get; init; }

    /// <summary>
    /// Gets the public types that differ.
    /// </summary>
    public required NameChanges PublicTypes { get; init; }

    /// <summary>
    /// Gets why the module isn't proven yet, or <see langword="null"/> when nothing is left to prove.
    /// </summary>
    public string NotProven => State switch
    {
        ModuleState.Gone => null,
        ModuleState.Same => null,
        _ when Module.NamedBy.Count == 0 => "No test names it",
        _ when Module.NamedBy.All(kind => kind == TestKind.Unit) => "No test on a site names it",
        _ => "Named by tests on a site; the module check has not run",
    };
}
