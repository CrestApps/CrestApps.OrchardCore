using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Taxation.Services;

/// <summary>
/// Hears that an income tax rule was added or changed, by a person, a recipe or a deployment plan, such as Payroll,
/// which looks for pay the rule applies to. Register one with <c>TryAddEnumerable</c> as a scoped service. It is told
/// after the rule is saved, so it adds no check to a rule.
/// </summary>
public interface IIncomeTaxRuleObserver
{
    /// <summary>
    /// Hears that a rule was saved.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <param name="added">Whether the rule is new.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task SavedAsync(IncomeTaxRule rule, bool added, CancellationToken cancellationToken = default);
}
