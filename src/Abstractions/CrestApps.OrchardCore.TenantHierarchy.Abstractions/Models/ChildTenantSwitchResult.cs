namespace CrestApps.OrchardCore.TenantHierarchy.Models;

/// <summary>
/// The outcome of moving a child tenant to another database and folder.
/// </summary>
/// <param name="Result">Whether it was moved. When it wasn't, it goes on as before.</param>
/// <param name="KeptId">The identifier of what it had before, which is kept, or <see langword="null"/>.</param>
public sealed record ChildTenantSwitchResult(TenantHierarchyResult Result, string KeptId);
