using CrestApps.OrchardCore.Addresses;
using CrestApps.OrchardCore.Addresses.Indexes;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using OrchardCore.Documents;
using YesSql;

namespace CrestApps.OrchardCore.Addresses.Services;

/// <summary>
/// Resolves the available countries from published <c>Country</c> content items, falling back to the canonical ISO
/// country list when the site has none, and for the countries that are still to be seeded.
/// </summary>
public sealed class ContentCountryService : ICountryService
{
    private readonly ISession _session;
    private readonly IDocumentManager<ResumableStepsDocument> _steps;

    /// <summary>
    /// Initializes a new instance of the <see cref="ContentCountryService"/> class.
    /// </summary>
    /// <param name="session">The YesSql session used to query the geographic area index.</param>
    /// <param name="steps">The document that tells which countries are still to be seeded.</param>
    public ContentCountryService(
        ISession session,
        IDocumentManager<ResumableStepsDocument> steps)
    {
        _session = session;
        _steps = steps;
    }

    /// <inheritdoc />
    public async ValueTask<IReadOnlyList<CountryInfo>> GetCountriesAsync()
    {
        // Read before the countries, so that a country the seed is done with is among them.
        var steps = await _steps.GetOrCreateImmutableAsync();
        var isSeeding = steps.Pending.TryGetValue(CountrySeedStep.StepName, out var seed);
        var indexed = isSeeding
            ? await _session.QueryIndex<CountryIndex>().ListAsync()
            : await _session.QueryIndex<CountryIndex>(index => index.Published).ListAsync();

        var countries = new List<CountryInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var area in indexed.Where(country => country.Published))
        {
            var code = area.Code?.Trim();

            if (string.IsNullOrWhiteSpace(code) || !seen.Add(code))
            {
                continue;
            }

            var name = string.IsNullOrWhiteSpace(area.DisplayText)
                ? code
                : area.DisplayText;

            countries.Add(new CountryInfo(code.ToUpperInvariant(), name));
        }

        // The ones already there must not become the only countries the site offers while the rest is still to be seeded.
        if (isSeeding)
        {
            // The seed leaves the countries the site unpublished or removed alone as well.
            seen.UnionWith(indexed.GetManagedCodes());
            countries.AddRange(CountrySeedProgress.Read(seed).GetRemainingCountries().Where(country => seen.Add(country.Code)));
        }

        if (countries.Count == 0)
        {
            return CountryProvider.GetCountries();
        }

        return countries
            .OrderBy(country => country.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }
}
