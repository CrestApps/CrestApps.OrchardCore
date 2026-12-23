namespace CrestApps.OrchardCore.TenantHierarchy.Models;

/// <summary>
/// What a request that a child tenant is suspended or running did.
/// </summary>
/// <param name="Result">Whether the child tenant is in the wanted state, with the reason when it is not.</param>
/// <param name="Changed">Whether this call changed the child tenant, as opposed to finding it in the wanted state.</param>
/// <param name="Suspension">Who suspended the child tenant and why: the suspension it has, or the one that was lifted.</param>
public readonly record struct ChildTenantStateChange(TenantHierarchyResult Result, bool Changed, ChildTenantSuspension Suspension);
