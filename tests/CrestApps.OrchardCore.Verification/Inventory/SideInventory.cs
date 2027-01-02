namespace CrestApps.OrchardCore.Verification.Inventory;

/// <summary>
/// What one side declares.
/// </summary>
/// <param name="Modules">The modules and themes, by name.</param>
/// <param name="Libraries">The projects under <c>src</c> that belong to no module, such as shared libraries and hosts, by name.</param>
internal sealed record SideInventory(IReadOnlyDictionary<string, ModuleEntry> Modules, IReadOnlyDictionary<string, ModuleEntry> Libraries);
