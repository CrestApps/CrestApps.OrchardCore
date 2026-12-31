using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Geo.Models;
using CrestApps.OrchardCore.Geo.Services;

namespace CrestApps.OrchardCore.PlaywrightTests.Infrastructure;

/// <summary>
/// Stands in for the Census Bureau's geocoder, which a journey never calls: it knows two public buildings in Ohio.
/// </summary>
internal sealed class PublicBuildingAreaProvider : IAddressAreaProvider
{
    public Task<IReadOnlyList<AddressAreaMatch>> FindAsync(Address address, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<AddressAreaMatch>>(address.City switch
        {
            "Columbus" =>
            [
                new("65 E STATE ST, COLUMBUS, OH, 43215",
                [
                    new(AddressAreaKind.County, "39049", "Franklin County"),
                    new(AddressAreaKind.Municipality, "3918000", "Columbus city"),
                    new(AddressAreaKind.CountySubdivision, "3904918000", "Columbus city"),
                    new(AddressAreaKind.SchoolDistrict, "3904380", "Columbus City School District"),
                ]),
            ],
            "Columbus Grove" =>
            [
                new("201 S MAIN ST, COLUMBUS GROVE, OH, 45830",
                [
                    new(AddressAreaKind.County, "39137", "Putnam County"),
                    new(AddressAreaKind.Municipality, "3918014", "Columbus Grove village"),
                    new(AddressAreaKind.CountySubdivision, "3913763380", "Pleasant township"),
                    new(AddressAreaKind.SchoolDistrict, "3904931", "Columbus Grove Local School District"),
                ]),
            ],
            _ => [],
        });
}
