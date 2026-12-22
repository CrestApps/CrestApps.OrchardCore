namespace CrestApps.OrchardCore.TenantHierarchy.Models;

/// <summary>
/// What an automation did to one child tenant.
/// </summary>
/// <param name="Entry">The registry entry.</param>
/// <param name="Result">Whether the child tenant is in the wanted state, with the reason when it is not.</param>
/// <param name="Changed">Whether this call changed the child tenant, as opposed to finding it in the wanted state.</param>
public sealed record ChildTenantChange(ChildTenantEntry Entry, TenantHierarchyResult Result, bool Changed);
