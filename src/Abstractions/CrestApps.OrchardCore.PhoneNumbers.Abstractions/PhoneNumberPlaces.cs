namespace CrestApps.OrchardCore.PhoneNumbers;

/// <summary>
/// The places a telephone number can belong to.
/// </summary>
public sealed record PhoneNumberPlaces
{
    /// <summary>
    /// A number nothing is known about.
    /// </summary>
    public static readonly PhoneNumberPlaces Unknown = new();

    /// <summary>
    /// Gets the country, such as <c>US</c>; or <see langword="null"/> when the number belongs to none, such as a
    /// toll-free number of the North American plan.
    /// </summary>
    public string CountryCode { get; init; }

    /// <summary>
    /// Gets the states or provinces as ISO 3166-2 codes, such as <c>US-FL</c>. It is empty when the country has none
    /// here or the number doesn't say.
    /// </summary>
    public IReadOnlyList<string> Subdivisions { get; init; } = [];

    /// <summary>
    /// Gets the time zones of the number's area, as IANA names.
    /// </summary>
    public IReadOnlyList<string> TimeZoneIds { get; init; } = [];

    /// <summary>
    /// Gets a value indicating whether the number belongs to a place.
    /// </summary>
    public bool IsGeographic { get; init; }
}
