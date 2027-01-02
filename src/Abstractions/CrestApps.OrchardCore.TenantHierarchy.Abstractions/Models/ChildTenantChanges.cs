namespace CrestApps.OrchardCore.TenantHierarchy.Models;

/// <summary>
/// What an automation did to the child tenants it named.
/// </summary>
/// <param name="Refusal">Why no child tenant was touched, or <see langword="null"/>.</param>
/// <param name="Items">The child tenants, with the outcome of each.</param>
/// <param name="Skipped">
/// The child tenants of the owner that could not be changed, with the reason. They do not count when the owner has more
/// than one, and they do not make the change of the others fail.
/// </param>
public sealed record ChildTenantChanges(TenantHierarchyResult Refusal, IReadOnlyList<ChildTenantChange> Items, IReadOnlyList<ChildTenantChange> Skipped)
{
    /// <summary>
    /// Gets a value indicating whether every child tenant that was named and could be changed is in the wanted state.
    /// </summary>
    public bool Succeeded => Refusal is null && Items.All(item => item.Result.Succeeded);

    /// <summary>
    /// Gets a value indicating whether the only obstacle is that another run is changing a child tenant, so the same
    /// request can succeed a moment later.
    /// </summary>
    public bool IsBusy => Refusal is not null
        ? Refusal.IsBusy
        : !Succeeded && Items.All(item => item.Result.Succeeded || item.Result.IsBusy);

    /// <summary>
    /// Returns every reason a child tenant is not in the wanted state, or <see langword="null"/>.
    /// </summary>
    public string GetError()
        => Refusal?.Error ?? (Succeeded
            ? null
            : string.Join(' ', Items.Where(item => !item.Result.Succeeded).Select(item => $"{item.Entry.DisplayName}: {item.Result.Error}")));
}
