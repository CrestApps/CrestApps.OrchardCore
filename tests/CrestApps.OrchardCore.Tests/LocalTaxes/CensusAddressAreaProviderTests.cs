using System.Net;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Geo.Census;
using CrestApps.OrchardCore.Geo.Models;
using CrestApps.OrchardCore.Geo.Services;
using CrestApps.OrchardCore.Tests.Plaid;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging.Abstractions;

namespace CrestApps.OrchardCore.Tests.LocalTaxes;

/// <summary>
/// The geocoder of the Census Bureau is asked for an address without who lives there, and its areas are read.
/// </summary>
public sealed class CensusAddressAreaProviderTests
{
    private const string Path = "geocoder/geographies/address";

    private const string Columbus = """
        {"result":{"addressMatches":[{"matchedAddress":"65 E STATE ST, COLUMBUS, OH, 43215","geographies":{
        "Incorporated Places":[{"GEOID":"3918000","NAME":"Columbus city"}],
        "Counties":[{"GEOID":"39049","NAME":"Franklin County"}],
        "County Subdivisions":[{"GEOID":"3904918000","NAME":"Columbus city"}],
        "Unified School Districts":[{"GEOID":"3904380","NAME":"Columbus City School District"}]}}]}}
        """;

    [Fact]
    public async Task AnAddress_GivesItsAreas_AndSendsNoName()
    {
        // Arrange
        var handler = new FakePlaidHandler().Answer(Path, Columbus);

        // Act
        var match = Assert.Single(await Provider(handler).FindAsync(Address(), TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(new AddressArea(AddressAreaKind.Municipality, "3918000", "Columbus city"), match.Find(AddressAreaKind.Municipality));
        Assert.Equal("Franklin County", match.Find(AddressAreaKind.County).Name);
        Assert.Null(match.Find(AddressAreaKind.ConsolidatedCity));

        var uri = Assert.Single(handler.Calls).Request.RequestUri;
        var query = QueryHelpers.ParseQuery(uri.Query);

        Assert.Equal("geocoding.geo.census.gov", uri.Host);
        Assert.Equal("65 E State St", query["street"]);
        Assert.DoesNotContain("Reyes", uri.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Apt", uri.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("CA", "1 Main St")]
    [InlineData("US", null)]
    public async Task AnAddressItCannotKnow_IsNotSent(string country, string street)
    {
        var handler = new FakePlaidHandler();

        Assert.Empty(await Provider(handler).FindAsync(new Address { Country = country, AddressLine1 = street, City = "Toronto" }, TestContext.Current.CancellationToken));
        Assert.Empty(handler.Calls);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "{}")]
    [InlineData(HttpStatusCode.OK, "<html>")]
    [InlineData(HttpStatusCode.OK, "{}")]
    public async Task AnAnswerItCannotRead_IsAProviderError(HttpStatusCode status, string body)
        => await Assert.ThrowsAsync<GeoProviderException>(() => Provider(new FakePlaidHandler().Answer(Path, body, status)).FindAsync(Address(), TestContext.Current.CancellationToken));

    private static Address Address()
        => new() { Name = "Ana Reyes", Country = "US", AddressLine1 = "65 E State St", AddressLine2 = "Apt 4", City = "Columbus", Region = "OH", PostalCode = "43215" };

    private static CensusAddressAreaProvider Provider(FakePlaidHandler handler)
        => new(new BaseAddressHttpClientFactory(handler), NullLogger<CensusAddressAreaProvider>.Instance);

    private sealed class BaseAddressHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name)
            => new(handler, disposeHandler: false) { BaseAddress = new Uri("https://geocoding.geo.census.gov/") };
    }
}
