namespace CrestApps.OrchardCore.Geo.Models;

/// <summary>
/// An address a provider found, with the areas it lies in.
/// </summary>
/// <param name="Address">The address as the provider writes it.</param>
/// <param name="Areas">The areas.</param>
public sealed record AddressAreaMatch(string Address, IReadOnlyList<AddressArea> Areas)
{
    /// <summary>
    /// Finds the area of a kind.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The area, or <see langword="null"/>.</returns>
    public AddressArea Find(AddressAreaKind kind)
        => Areas.FirstOrDefault(area => area.Kind == kind);
}
