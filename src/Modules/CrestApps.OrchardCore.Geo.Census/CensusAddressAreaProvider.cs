using System.Text.Json;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Geo.Models;
using CrestApps.OrchardCore.Geo.Services;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Geo.Census;

/// <summary>
/// Finds the areas of an address with the geocoder of the U.S. Census Bureau. The street, city, state and ZIP code are
/// sent; a name, a company and the second address line aren't.
/// </summary>
public sealed class CensusAddressAreaProvider : IAddressAreaProvider
{
    /// <summary>
    /// The named HTTP client.
    /// </summary>
    public const string HttpClientName = "CensusGeocoder";

    private static readonly (string Layer, AddressAreaKind Kind)[] _layers =
    [
        ("Counties", AddressAreaKind.County),
        ("Incorporated Places", AddressAreaKind.Municipality),
        ("Consolidated Cities", AddressAreaKind.ConsolidatedCity),
        ("County Subdivisions", AddressAreaKind.CountySubdivision),
        ("Unified School Districts", AddressAreaKind.SchoolDistrict),
    ];

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="CensusAddressAreaProvider"/> class.
    /// </summary>
    /// <param name="httpClientFactory">The HTTP client factory.</param>
    /// <param name="logger">The logger.</param>
    public CensusAddressAreaProvider(IHttpClientFactory httpClientFactory, ILogger<CensusAddressAreaProvider> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<AddressAreaMatch>> FindAsync(Address address, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(address);

        if (string.IsNullOrWhiteSpace(address.AddressLine1) || (address.Country is { Length: > 0 } country && !string.Equals(country.Trim(), "US", StringComparison.OrdinalIgnoreCase)))
        {
            return [];
        }

        var query = QueryHelpers.AddQueryString("geocoder/geographies/address", new Dictionary<string, string>
        {
            ["street"] = address.AddressLine1.Trim(),
            ["city"] = address.City?.Trim(),
            ["state"] = address.Region?.Trim(),
            ["zip"] = address.PostalCode?.Trim(),
            ["benchmark"] = "Public_AR_Current",
            ["vintage"] = "Current_Current",
            ["layers"] = string.Join(',', _layers.Select(layer => layer.Layer)),
            ["format"] = "json",
        });

        try
        {
            using var client = _httpClientFactory.CreateClient(HttpClientName);
            using var response = await client.GetAsync(query, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                // The address is personal: neither it nor the request is logged.
                _logger.LogWarning("The Census geocoder answered {StatusCode}.", (int)response.StatusCode);

                throw new GeoProviderException("The Census geocoder gave no answer.");
            }

            using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken));

            return [.. document.RootElement.GetProperty("result").GetProperty("addressMatches").EnumerateArray().Select(Read)];
        }
        catch (Exception exception) when (exception is not GeoProviderException && !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("The Census geocoder could not be read: {ExceptionType}.", exception.GetType().Name);

            throw new GeoProviderException("The Census geocoder could not be read.");
        }
    }

    private static AddressAreaMatch Read(JsonElement match)
    {
        var areas = new List<AddressArea>();

        if (match.TryGetProperty("geographies", out var geographies))
        {
            foreach (var (layer, kind) in _layers)
            {
                if (geographies.TryGetProperty(layer, out var found))
                {
                    areas.AddRange(found.EnumerateArray().Select(area => new AddressArea(kind, area.GetProperty("GEOID").GetString(), area.GetProperty("NAME").GetString())));
                }
            }
        }

        return new AddressAreaMatch(match.GetProperty("matchedAddress").GetString(), areas);
    }
}
