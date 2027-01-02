using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Geo.Models;

namespace CrestApps.OrchardCore.Geo.Services;

/// <summary>
/// Finds the county, municipality and school district an address lies in. The city of a mailing address often isn't the
/// municipality the place is in.
/// </summary>
public interface IAddressAreaProvider
{
    /// <summary>
    /// Finds the areas of an address.
    /// </summary>
    /// <param name="address">The address. It may be sent to an outside service.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The addresses that match, none when it isn't known.</returns>
    /// <exception cref="GeoProviderException">The provider could not be reached or gave no answer.</exception>
    Task<IReadOnlyList<AddressAreaMatch>> FindAsync(Address address, CancellationToken cancellationToken = default);
}
