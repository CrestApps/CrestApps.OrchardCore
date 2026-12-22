namespace CrestApps.OrchardCore.TenantHierarchy.Models;

/// <summary>
/// The outcome of a request that a child tenant exists.
/// </summary>
/// <param name="Result">Whether the child tenant exists and is set up, with the reason when it is not.</param>
/// <param name="Entry">The registry entry, or <see langword="null"/> when there is none.</param>
/// <param name="Created">Whether this request created the child tenant, as opposed to finding it.</param>
public sealed record EnsureChildTenantResult(TenantHierarchyResult Result, ChildTenantEntry Entry, bool Created)
{
    /// <summary>
    /// Returns the outcome of a request that left no child tenant.
    /// </summary>
    /// <param name="error">Why the request failed.</param>
    public static EnsureChildTenantResult Failed(string error)
        => new(TenantHierarchyResult.Failure(error), null, false);
}
