namespace CrestApps.OrchardCore.Verification.Inventory;

/// <summary>
/// What one side declares.
/// </summary>
/// <param name="Modules">The modules and themes, by name.</param>
/// <param name="SharedPermissions">The names of the permissions that libraries of no module declare.</param>
internal sealed record SideInventory(IReadOnlyDictionary<string, ModuleEntry> Modules, IReadOnlyList<string> SharedPermissions);
