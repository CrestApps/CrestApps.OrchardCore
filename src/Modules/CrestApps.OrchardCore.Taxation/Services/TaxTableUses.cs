using CrestApps.Core.Services;
using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Taxation.Services;

/// <summary>
/// What still uses a tax table, which keeps it from being deleted: the tax rules that look their rate up in it and the
/// records of other modules (<see cref="ITaxTableUsage"/>), such as income tax rules. The Tax Tables page and the
/// <c>deleteTaxTable</c> AI tool both check it.
/// </summary>
/// <param name="RuleCount">How many tax rules use the table.</param>
/// <param name="Others">What else uses it, as the usages describe it.</param>
internal sealed record TaxTableUses(int RuleCount, IReadOnlyList<string> Others)
{
    /// <summary>
    /// Gets whether anything uses the table.
    /// </summary>
    public bool Any
        => RuleCount > 0 || Others.Count > 0;

    /// <summary>
    /// Finds what uses a table.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <param name="rules">The tax rules.</param>
    /// <param name="usages">The other modules' usages.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What uses it.</returns>
    public static async Task<TaxTableUses> FindAsync(TaxTable table, INamedCatalog<TaxRule> rules, IEnumerable<ITaxTableUsage> usages, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(rules);

        var ruleCount = (await rules.GetAllAsync(cancellationToken))
            .Count(rule => string.Equals(rule.TaxTableId, table.ItemId, StringComparison.OrdinalIgnoreCase));
        var others = new List<string>();

        // The rules are checked first, as the page always did: with rules, the others are not asked.
        if (ruleCount == 0)
        {
            foreach (var usage in usages ?? [])
            {
                if (await usage.GetUsagesAsync(table, cancellationToken) is { Count: > 0 } uses)
                {
                    others.AddRange(uses);

                    break;
                }
            }
        }

        return new TaxTableUses(ruleCount, others);
    }
}
