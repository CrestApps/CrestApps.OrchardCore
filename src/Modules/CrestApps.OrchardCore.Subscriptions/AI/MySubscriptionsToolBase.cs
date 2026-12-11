using System.Security.Claims;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Models;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Subscriptions.AI;

/// <summary>
/// A tool for the signed-in customer's own subscriptions and sites. It needs <c>ManageOwnSubscriptions</c>, as the
/// customer's subscription pages, acts only for the caller (their user id claim, never a user name or an id passed in),
/// and reads someone else's record as not found.
/// </summary>
internal abstract class MySubscriptionsToolBase : SubscriptionsAIToolBase
{
    /// <inheritdoc/>
    protected override Permission Permission => SubscriptionPermissions.ManageOwnSubscriptions;

    /// <summary>
    /// Gets the caller's own user id.
    /// </summary>
    /// <param name="caller">The caller.</param>
    /// <returns>The user id, or <see langword="null"/> when the caller has none.</returns>
    protected static string GetOwnerId(ClaimsPrincipal caller)
    {
        var userId = caller?.FindFirstValue(ClaimTypes.NameIdentifier);

        return string.IsNullOrEmpty(userId) ? null : userId;
    }

    /// <summary>
    /// Describes one of the customer's own subscriptions, in their time zone. The payment provider's ids are never given.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="subscription">The subscription.</param>
    /// <param name="utcNow">The current UTC time.</param>
    /// <returns>The allow-listed fields.</returns>
    protected static async Task<Dictionary<string, object>> DescribeOwnAsync(IServiceProvider services, Subscription subscription, DateTime utcNow)
        => new()
        {
            ["id"] = subscription.ItemId,
            ["plan"] = subscription.Title,
            ["status"] = ToCamel(subscription.Status.ToString()),
            ["hasAccess"] = subscription.IsCurrent(utcNow),
            ["amount"] = subscription.Amount,
            ["tax"] = subscription.TaxAmount,
            ["total"] = subscription.TotalAmount,
            ["currency"] = subscription.Currency,
            ["billingEvery"] = $"{subscription.BillingDuration} {subscription.DurationType}",
            ["nextBilling"] = subscription.Status is SubscriptionStatus.Canceled or SubscriptionStatus.Expired || subscription.CancelAtPeriodEnd
                ? null
                : await LocalTimeAsync(services, subscription.NextBillingUtc),
            ["currentPeriodEnds"] = await LocalTimeAsync(services, subscription.CurrentPeriodEndUtc),
            ["trialEnds"] = await LocalTimeAsync(services, subscription.TrialEndsUtc),
            ["cancelAtPeriodEnd"] = subscription.CancelAtPeriodEnd,
            ["canceled"] = await LocalTimeAsync(services, subscription.CanceledUtc),
            ["started"] = await LocalTimeAsync(services, subscription.CreatedUtc),
        };
}
