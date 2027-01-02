namespace CrestApps.OrchardCore.TenantHierarchy.Models;

/// <summary>
/// What the parent tenant says about a request for a new child tenant, before anything is created.
/// </summary>
/// <param name="Errors">
/// Why the request is refused, by the name of the property of <see cref="CreateChildTenantRequest"/>. It is empty when the
/// request would be accepted now.
/// </param>
/// <param name="Address">The address the child tenant would answer on, or <see langword="null"/> when its slug is not valid.</param>
public sealed record ChildTenantRequestCheck(IReadOnlyDictionary<string, string> Errors, string Address)
{
    /// <summary>
    /// Gets a value indicating whether the request would be accepted now.
    /// </summary>
    public bool IsValid => Errors.Count == 0;
}
