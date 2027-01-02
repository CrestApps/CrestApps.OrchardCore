using CrestApps.OrchardCore.Subscriptions.Models;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Subscriptions.Services;

/// <summary>
/// Knows what one kind of thing a plan delivers, such as a role or a site, means for a change of plan: whether the change is
/// possible, and what the subscriber gains, loses or can no longer add to.
/// </summary>
public interface ISubscriptionPlanChangeRule
{
    /// <summary>
    /// Says why the plan of an agreement can't be changed at all right now.
    /// </summary>
    /// <param name="subscription">The agreement.</param>
    /// <param name="current">The plan it is on, or <see langword="null"/> when that is gone.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The problem, or <see cref="SubscriptionPlanChangeProblem.None"/>.</returns>
    Task<SubscriptionPlanChangeProblem> CheckAsync(Subscription subscription, ContentItem current, CancellationToken cancellationToken = default)
        => Task.FromResult(SubscriptionPlanChangeProblem.None);

    /// <summary>
    /// Says whether one plan may replace another.
    /// </summary>
    /// <param name="current">The plan the agreement is on, or <see langword="null"/> when that is gone.</param>
    /// <param name="target">The other plan.</param>
    /// <returns>Whether the change can be offered.</returns>
    bool Allows(ContentItem current, ContentItem target)
        => true;

    /// <summary>
    /// Describes what is different with another plan.
    /// </summary>
    /// <param name="subscription">The agreement.</param>
    /// <param name="current">The plan it is on, or <see langword="null"/> when that is gone.</param>
    /// <param name="target">The other plan.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The differences, empty when there are none.</returns>
    Task<IReadOnlyList<SubscriptionPlanChangeNote>> DescribeAsync(Subscription subscription, ContentItem current, ContentItem target, CancellationToken cancellationToken = default);
}
