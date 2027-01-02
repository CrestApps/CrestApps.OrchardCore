using CrestApps.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// The YesSql store of the billing posting rules.
/// </summary>
public interface IBillingPostingRuleStore : ICatalog<BillingPostingRule>
{
    /// <summary>
    /// Lists the rules that run, by name.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The rules.</returns>
    Task<IReadOnlyList<BillingPostingRule>> ListEnabledAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the rule with a name, whatever its case.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The rule, or <see langword="null"/>.</returns>
    Task<BillingPostingRule> FindByNameAsync(string name, CancellationToken cancellationToken = default);
}
