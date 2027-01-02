namespace CrestApps.OrchardCore.TenantHierarchy.Models;

/// <summary>
/// The place that was made for a child tenant, or why none could be made.
/// </summary>
/// <param name="Result">Whether it was made.</param>
/// <param name="Place">The place, or <see langword="null"/>.</param>
public sealed record ChildTenantPlaceResult(TenantHierarchyResult Result, ChildTenantPlace Place);
