using CrestApps.OrchardCore.TenantHierarchy.Models;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// Builds the rules a tenant purchase is held to from the operator's onboarding settings.
/// </summary>
public interface ITenantPurchaseRulesProvider
{
    /// <summary>
    /// Gets the rules for a purchase of a plan.
    /// </summary>
    /// <param name="planRecipeName">The recipe the plan names.</param>
    /// <param name="cancellationToken">The token that cancels the work when the request is aborted.</param>
    /// <returns>The rules.</returns>
    Task<TenantPurchaseRules> GetRulesAsync(string planRecipeName, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the recipe the plan named when it was bought, read from the checkout's new-site step, which the server
    /// wrote from the plan; <see langword="null"/> when the checkout or its step can't be found.
    /// </summary>
    /// <param name="checkoutSessionId">The checkout the site was bought with.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<string> GetPlanRecipeNameAsync(string checkoutSessionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the feature profile the plan named when it was bought, read from the checkout's new-site step as
    /// <see cref="GetPlanRecipeNameAsync"/> reads the recipe. <see langword="null"/> when the checkout or its step can't be
    /// found.
    /// </summary>
    /// <param name="checkoutSessionId">The checkout the site was bought with.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<string> GetPlanFeatureProfileAsync(string checkoutSessionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the feature profile the published plan names now, for a site bought before plans had to name one: what the
    /// operator has chosen since, never the buyer's word. <see langword="null"/> when the checkout recorded a profile
    /// (<see cref="GetPlanFeatureProfileAsync"/>) or can't be found, or the plan still names none.
    /// </summary>
    /// <param name="checkoutSessionId">The checkout session identifier.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<string> GetFeatureProfileNamedSinceAsync(string checkoutSessionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the plan a site bought with a checkout runs on: what the plan is called and the feature profile it names.
    /// </summary>
    /// <param name="checkoutSessionId">The checkout session.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<ChildTenantPlan> GetSoldPlanAsync(string checkoutSessionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns every reason the purchase is refused: <see cref="TenantPurchaseValidator.Validate"/>, and a prefix whose
    /// URLs this store already serves itself (the first segment of one of its routes or of one of its pages' paths, a
    /// module's or theme's id, or a top-level entry of the web root). The sites the request's buyer already owns don't
    /// hold the names around their hosts against them. A new purchase is also refused the name, prefix and hosts of a
    /// site bought earlier that is not built yet, a site waiting for its payment included.
    /// </summary>
    /// <param name="request">The normalized request.</param>
    /// <param name="rules">The rules.</param>
    /// <param name="tenants">The settings of every tenant on the host.</param>
    /// <param name="ignoreTenant">A tenant to leave out of the uniqueness checks: the one being set up. When set, the check
    /// is the one made before a bought site is set up, and the sites not built yet hold nothing against it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<IReadOnlyList<TenantPurchaseError>> ValidateAsync(
        TenantPurchaseRequest request,
        TenantPurchaseRules rules,
        IEnumerable<ShellSettings> tenants,
        string ignoreTenant = null,
        CancellationToken cancellationToken = default);
}
