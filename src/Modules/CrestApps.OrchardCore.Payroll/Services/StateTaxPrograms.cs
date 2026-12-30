using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Payroll.Services;

/// <summary>
/// The programs of the states' taxes, such as unemployment insurance or paid leave, that a person can be exempt from.
/// </summary>
internal static class StateTaxPrograms
{
    /// <summary>
    /// Names the programs that have a rule in some states, by their latest rule.
    /// </summary>
    /// <param name="rules">The income tax rules, or <see langword="null"/> without the Income Tax feature.</param>
    /// <param name="states">The states, such as US-CA.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The names, by program.</returns>
    public static async Task<Dictionary<string, string>> NamesAsync(IIncomeTaxRuleManager rules, IReadOnlyCollection<string> states, CancellationToken cancellationToken = default)
    {
        if (rules is null)
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        return (await rules.ListAsync(cancellationToken))
            .Where(rule => !string.IsNullOrWhiteSpace(rule.Program) && (states.Contains(rule.Jurisdiction, StringComparer.OrdinalIgnoreCase) || states.Contains(rule.CollectedBy, StringComparer.OrdinalIgnoreCase)))
            .GroupBy(rule => rule.Program.Trim().ToUpperInvariant(), StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.OrderByDescending(rule => rule.EffectiveFrom).First().Name, StringComparer.Ordinal);
    }
}
