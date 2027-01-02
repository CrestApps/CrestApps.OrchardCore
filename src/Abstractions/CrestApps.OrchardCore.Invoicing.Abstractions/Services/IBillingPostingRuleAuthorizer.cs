using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// Decides whether an automatic posting rule may post what it approves: a rule posts with the permission of the person
/// who saved it, only while they may still post billing. With no authorizer, rules only approve.
/// </summary>
public interface IBillingPostingRuleAuthorizer
{
    /// <summary>
    /// Gets whether a rule may post the items it approves.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when the person who saved it may still post billing.</returns>
    Task<bool> CanPostAsync(BillingPostingRule rule, CancellationToken cancellationToken = default);
}
