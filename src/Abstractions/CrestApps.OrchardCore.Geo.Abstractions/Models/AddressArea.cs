namespace CrestApps.OrchardCore.Geo.Models;

/// <summary>
/// A public area an address lies in.
/// </summary>
/// <param name="Kind">The kind of area.</param>
/// <param name="Code">The area's official code, such as a municipality's FIPS code with its state's in front (3918000).</param>
/// <param name="Name">The official name, such as Columbus city.</param>
public sealed record AddressArea(AddressAreaKind Kind, string Code, string Name);
