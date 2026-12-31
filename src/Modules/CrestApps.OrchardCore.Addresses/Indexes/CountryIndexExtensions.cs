namespace CrestApps.OrchardCore.Addresses.Indexes;

/// <summary>
/// Reads the rows of <see cref="CountryIndex"/>.
/// </summary>
internal static class CountryIndexExtensions
{
    /// <summary>
    /// Returns the codes of the countries that are the site's to manage: the ones it has an item for, published or not, and
    /// the ones it had an item for and removed. A code an item had only before it was corrected is not one of them.
    /// </summary>
    /// <param name="versions">Every row of the index: each version of each country has one.</param>
    /// <returns>The codes.</returns>
    public static HashSet<string> GetManagedCodes(this IEnumerable<CountryIndex> versions)
    {
        // An item has several versions only when the site makes the type versionable. For a removed one, its rows don't tell a
        // corrected code from a draft's, and only the last code counts: a country too many is seen and removed again, and one
        // that is missing is not noticed.
        return versions
            .GroupBy(version => version.ContentItemId, StringComparer.Ordinal)
            .SelectMany(country => country.Any(IsCurrent)
                ? country.Where(IsCurrent)
                : country.OrderByDescending(version => version.Id).Take(1))
            .Select(version => CountryCodeUtility.Normalize(version.Code))
            .ToHashSet(StringComparer.Ordinal);
    }

    private static bool IsCurrent(CountryIndex version)
        => version.Latest || version.Published;
}
