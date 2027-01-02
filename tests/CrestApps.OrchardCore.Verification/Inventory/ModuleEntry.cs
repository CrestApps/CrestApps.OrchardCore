namespace CrestApps.OrchardCore.Verification.Inventory;

/// <summary>
/// What a module or theme declares on one side.
/// </summary>
internal sealed class ModuleEntry
{
    /// <summary>
    /// Gets the assembly name.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// Gets the features of its manifest.
    /// </summary>
    public IReadOnlyList<FeatureEntry> Features { get; init; } = [];

    /// <summary>
    /// Gets its data migrations.
    /// </summary>
    public IReadOnlyList<MigrationEntry> Migrations { get; init; } = [];

    /// <summary>
    /// Gets the names of its recipe steps.
    /// </summary>
    public IReadOnlyList<string> RecipeSteps { get; init; } = [];

    /// <summary>
    /// Gets the names of the permissions it declares, its Abstractions and Core projects included.
    /// </summary>
    public IReadOnlyList<string> Permissions { get; init; } = [];

    /// <summary>
    /// Gets the full names of its public types, its Abstractions and Core projects included.
    /// </summary>
    public IReadOnlyList<string> PublicTypes { get; init; } = [];

    /// <summary>
    /// Gets the kinds of test that name it.
    /// </summary>
    public IReadOnlyList<TestKind> NamedBy { get; init; } = [];
}
