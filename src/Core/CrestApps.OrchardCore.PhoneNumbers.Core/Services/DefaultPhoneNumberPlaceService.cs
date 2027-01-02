using System.Collections.Frozen;

namespace CrestApps.OrchardCore.PhoneNumbers.Core.Services;

/// <summary>
/// Says which places a number belongs to: the state or province by its area code in the North American plan, and the
/// country elsewhere.
/// </summary>
public sealed class DefaultPhoneNumberPlaceService : IPhoneNumberPlaceService
{
    private const string ResourceName = "north-american-area-codes.txt";
    private const string NorthAmericanPrefix = "+1";
    private const int AreaCodeLength = 3;

    // More zones than any country but the largest has: the data then only says "somewhere in the plan".
    private const int MaximumTimeZones = 12;

    private readonly IPhoneNumberService _phoneNumbers;
    private readonly FrozenDictionary<string, PhoneNumberPlaces> _areaCodes;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultPhoneNumberPlaceService"/> class.
    /// </summary>
    /// <param name="phoneNumbers">The phone number service, which knows the country of a number.</param>
    public DefaultPhoneNumberPlaceService(IPhoneNumberService phoneNumbers)
    {
        _phoneNumbers = phoneNumbers;
        _areaCodes = ReadAreaCodes().ToFrozenDictionary(StringComparer.Ordinal);
    }

    /// <inheritdoc/>
    public PhoneNumberPlaces GetPlaces(PhoneNumber number)
    {
        if (!number.HasValue)
        {
            return PhoneNumberPlaces.Unknown;
        }

        if (number.Value.StartsWith(NorthAmericanPrefix, StringComparison.Ordinal) &&
            number.Value.Length >= NorthAmericanPrefix.Length + AreaCodeLength &&
            _areaCodes.TryGetValue(number.Value.Substring(NorthAmericanPrefix.Length, AreaCodeLength), out var places))
        {
            return places;
        }

        var country = _phoneNumbers.GetRegionCode(number.Value);

        // Toll-free and personal numbers of the North American plan count as American, and belong to nowhere. So do
        // international ones, whose country code stands for the whole world ("001").
        if (string.IsNullOrEmpty(country) || country == "001" || country is "US" or "CA")
        {
            return PhoneNumberPlaces.Unknown;
        }

        var timeZoneIds = _phoneNumbers.GetTimeZones(number.Value);

        return new PhoneNumberPlaces
        {
            CountryCode = country,
            TimeZoneIds = timeZoneIds.Count > MaximumTimeZones ? [] : timeZoneIds.Where(zone => zone != "Etc/Unknown").ToArray(),
            IsGeographic = true,
        };
    }

    private static IEnumerable<KeyValuePair<string, PhoneNumberPlaces>> ReadAreaCodes()
    {
        using var stream = typeof(DefaultPhoneNumberPlaceService).Assembly.GetManifestResourceStream(ResourceName);
        using var reader = new StreamReader(stream);

        while (reader.ReadLine() is string line)
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            var columns = line.Split('|', StringSplitOptions.TrimEntries);
            var subdivisions = columns[1].Split(' ', StringSplitOptions.RemoveEmptyEntries);

            yield return new KeyValuePair<string, PhoneNumberPlaces>(columns[0], new PhoneNumberPlaces
            {
                CountryCode = subdivisions[0][..2],
                Subdivisions = subdivisions,
                TimeZoneIds = columns[2].Split(' ', StringSplitOptions.RemoveEmptyEntries),
                IsGeographic = true,
            });
        }
    }
}
