using CrestApps.OrchardCore.Taxation.Core.Models;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

/// <summary>
/// Compares the income tax rules of a site with the taxes it is expected to have, for a year.
/// </summary>
public static class PayrollTaxCoverageReport
{
    /// <summary>
    /// Builds the report: a row for each jurisdiction that has a tax, a district's under its state.
    /// </summary>
    /// <param name="expected">The taxes the site is expected to have.</param>
    /// <param name="rules">The site's rules, every version.</param>
    /// <param name="year">The year, by pay date.</param>
    /// <returns>The rows, by jurisdiction.</returns>
    public static IReadOnlyList<PayrollTaxCoverage> Create(IEnumerable<IncomeTaxCoverage> expected, IEnumerable<IncomeTaxRule> rules, int year)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(rules);

        var (first, last) = (new DateOnly(year, 1, 1), new DateOnly(year, 12, 31));
        var byCode = rules
            .Where(rule => rule.Enabled && !string.IsNullOrEmpty(rule.TaxCode) && !string.IsNullOrEmpty(rule.Jurisdiction))
            .ToLookup(rule => rule.TaxCode, StringComparer.OrdinalIgnoreCase);

        // A tax is expected from its first day to its last.
        var taxes = expected
            .Where(tax => !(tax.EffectiveFrom > last) && !(tax.EffectiveTo < first))
            .Select(tax => (tax.TaxCode, Place: PlaceOf(tax.CollectedBy, tax.Jurisdiction), tax.Optional, From: tax.EffectiveFrom > first ? tax.EffectiveFrom.Value : first, To: tax.EffectiveTo < last ? tax.EffectiveTo.Value : last))
            .ToDictionary(tax => tax.TaxCode, StringComparer.OrdinalIgnoreCase);

        // A tax the site has a rule for that no pack expects, such as a city's.
        foreach (var versions in byCode.Where(versions => !taxes.ContainsKey(versions.Key)))
        {
            // One that ended for good before the year, or starts after it, isn't a tax of the year.
            if (versions.Any(rule => rule.EffectiveFrom <= last && (rule.EffectiveTo is null || rule.EffectiveTo >= first)))
            {
                taxes[versions.Key] = (versions.Key, PlaceOf(versions.First().CollectedBy, versions.First().Jurisdiction), true, first, last);
            }
        }

        return [.. taxes.Values
            .GroupBy(tax => tax.Place, StringComparer.OrdinalIgnoreCase)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => new PayrollTaxCoverage
            {
                Jurisdiction = group.Key,
                Year = year,
                Taxes = [.. group.OrderBy(tax => tax.TaxCode, StringComparer.Ordinal).Select(tax => Line(tax.TaxCode, tax.Optional, byCode[tax.TaxCode], tax.From, tax.To))],
            })];
    }

    private static PayrollTaxCoverageLine Line(string taxCode, bool optional, IEnumerable<IncomeTaxRule> versions, DateOnly first, DateOnly last)
    {
        var all = versions.OrderBy(rule => rule.EffectiveFrom).ToList();
        var year = all.Where(rule => rule.EffectiveFrom <= last && (rule.EffectiveTo is null || rule.EffectiveTo >= first)).ToList();
        DateOnly? missing = first;

        foreach (var rule in year.Where(rule => rule.EffectiveFrom <= missing))
        {
            missing = rule.EndsForGood || rule.EffectiveTo is null || rule.EffectiveTo >= last ? null : rule.EffectiveTo.Value.AddDays(1);

            if (missing is null)
            {
                break;
            }
        }

        // Repealed before the year: nothing is owed.
        if (year.Count == 0 && all.LastOrDefault(rule => rule.EffectiveTo < first) is { EndsForGood: true })
        {
            missing = null;
        }

        return new PayrollTaxCoverageLine(
            taxCode,
            (year.LastOrDefault() ?? all.LastOrDefault())?.Name,
            optional,
            missing,
            year.Count == 0 ? IncomeTaxEvidence.None : year.Min(rule => rule.Evidence),
            year.Count > 0 && year.All(rule => rule.IsVerified),
            [.. year.Select(rule => rule.SourceId).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal)]);
    }

    // The state a tax belongs to: US-NY for New York City's, which the state collects.
    private static string PlaceOf(string collectedBy, string jurisdiction)
        => string.Join('-', (string.IsNullOrEmpty(collectedBy) || !collectedBy.Contains('-', StringComparison.Ordinal) ? jurisdiction : collectedBy).ToUpperInvariant().Split('-').Take(2));
}
