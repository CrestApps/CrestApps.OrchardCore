using System.Globalization;
using CrestApps.OrchardCore.Classifieds.Models;

namespace CrestApps.OrchardCore.Classifieds.Services;

/// <summary>
/// The rules of a listing's place, for the listing editor and the AI tools alike: the place is trimmed and cut at 200
/// characters, and the coordinates are kept only as a valid pair, or both cleared.
/// </summary>
internal static class ClassifiedPartRules
{
    /// <summary>
    /// The longest place a listing keeps.
    /// </summary>
    public const int MaxPlaceLength = 200;

    /// <summary>
    /// Sets a listing's place and coordinates.
    /// </summary>
    /// <param name="part">The listing's part.</param>
    /// <param name="place">The place, or <see langword="null"/>.</param>
    /// <param name="latitude">The latitude as typed, or <see langword="null"/>.</param>
    /// <param name="longitude">The longitude as typed, or <see langword="null"/>.</param>
    /// <returns><see langword="false"/> when the coordinates are not a valid pair; they are then left as they were.</returns>
    public static bool TryApplyLocation(ClassifiedPart part, string place, string latitude, string longitude)
    {
        ArgumentNullException.ThrowIfNull(part);

        part.Place = string.IsNullOrWhiteSpace(place) ? null : place.Trim()[..Math.Min(place.Trim().Length, MaxPlaceLength)];

        var hasLatitude = TryParse(latitude, out var lat);
        var hasLongitude = TryParse(longitude, out var lon);

        if (hasLatitude != hasLongitude || (hasLatitude && !GeoDistance.IsValid(lat, lon)))
        {
            return false;
        }

        part.Latitude = hasLatitude ? lat : null;
        part.Longitude = hasLongitude ? lon : null;

        return true;
    }

    /// <summary>
    /// Writes a coordinate as the editor shows it.
    /// </summary>
    /// <param name="value">The coordinate.</param>
    /// <returns>The text, or <see langword="null"/>.</returns>
    public static string Format(double? value)
        => value?.ToString("0.######", CultureInfo.InvariantCulture);

    private static bool TryParse(string value, out double number)
    {
        number = 0d;

        return !string.IsNullOrWhiteSpace(value) && double.TryParse(value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out number);
    }
}
