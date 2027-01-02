using System.Globalization;
using CrestApps.OrchardCore.OutboundRules.Reference;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// The people of a run. Their numbers are in the range that is set aside for fiction, so a run that reached a real carrier by
/// mistake would reach nobody.
/// </summary>
public static class People
{
    // Where a number is from is all a campaign knows of a person here.
    private static readonly (string AreaCode, PossiblePlace Place)[] _places =
    [
        ("212", new PossiblePlace("US-NY", "America/New_York")),
        ("305", new PossiblePlace("US-FL", "America/New_York")),
        ("214", new PossiblePlace("US-TX", "America/Chicago")),
        ("312", new PossiblePlace("US-IL", "America/Chicago")),
        ("602", new PossiblePlace("US-AZ", "America/Phoenix")),
        ("206", new PossiblePlace("US-WA", "America/Los_Angeles")),
        ("415", new PossiblePlace("US-CA", "America/Los_Angeles")),
        ("617", new PossiblePlace("US-MA", "America/New_York")),
        ("404", new PossiblePlace("US-GA", "America/New_York")),
        ("303", new PossiblePlace("US-CO", "America/Denver")),
        ("702", new PossiblePlace("US-NV", "America/Los_Angeles")),
        ("504", new PossiblePlace("US-LA", "America/Chicago")),
    ];

    /// <summary>
    /// How many people there are numbers for.
    /// </summary>
    public static int Count { get; } = _places.Length * 99;

    /// <summary>
    /// Gets the number of a person.
    /// </summary>
    /// <param name="person">Which person: 1 and up.</param>
    /// <returns>The number.</returns>
    public static string GetNumber(int person)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(person, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(person, Count);

        var index = person - 1;
        var line = (index / _places.Length).ToString("00", CultureInfo.InvariantCulture);

        return $"+1{_places[index % _places.Length].AreaCode}55501{line}";
    }

    /// <summary>
    /// Gets where a number is from.
    /// </summary>
    /// <param name="number">The number of somebody made here.</param>
    /// <returns>The place.</returns>
    public static PossiblePlace GetPlace(string number)
        => _places.First(place => number.StartsWith($"+1{place.AreaCode}", StringComparison.Ordinal)).Place;
}
