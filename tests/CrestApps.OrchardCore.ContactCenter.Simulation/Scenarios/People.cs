using System.Globalization;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// The people of a run. Their numbers are in the range that is set aside for fiction, so a run that reached a real carrier by
/// mistake would reach nobody.
/// </summary>
public static class People
{
    private static readonly string[] _areaCodes = ["212", "305", "214", "312", "602", "206", "415", "617", "404", "303", "702", "504"];

    /// <summary>
    /// How many people there are numbers for.
    /// </summary>
    public static int Count { get; } = _areaCodes.Length * 99;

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
        var line = (index / _areaCodes.Length).ToString("00", CultureInfo.InvariantCulture);

        return $"+1{_areaCodes[index % _areaCodes.Length]}55501{line}";
    }
}
