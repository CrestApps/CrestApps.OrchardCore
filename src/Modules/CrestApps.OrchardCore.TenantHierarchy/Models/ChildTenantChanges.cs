namespace CrestApps.OrchardCore.TenantHierarchy.Models;

/// <summary>
/// What an automation did to the child tenants it named.
/// </summary>
/// <param name="Error">Why no child tenant was touched, or <see langword="null"/>.</param>
/// <param name="Items">The child tenants, with the outcome of each.</param>
public sealed record ChildTenantChanges(string Error, IReadOnlyList<ChildTenantChange> Items)
{
    /// <summary>
    /// Gets a value indicating whether every child tenant that was named is in the wanted state.
    /// </summary>
    public bool Succeeded => Error is null && Items.All(item => item.Result.Succeeded);

    /// <summary>
    /// Returns every reason a child tenant is not in the wanted state, or <see langword="null"/>.
    /// </summary>
    public string GetError()
        => Error ?? (Succeeded
            ? null
            : string.Join(' ', Items.Where(item => !item.Result.Succeeded).Select(item => $"{item.Entry.DisplayName}: {item.Result.Error}")));
}
