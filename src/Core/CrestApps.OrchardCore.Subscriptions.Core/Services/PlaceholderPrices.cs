using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// Tells a plan whose price is still the example a recipe gave it from one whose price the store decided.
/// </summary>
public static class PlaceholderPrices
{
    /// <summary>
    /// Gets whether a plan still has the example price it came with. Changing the price, or selling the plan at named
    /// prices, decides it.
    /// </summary>
    /// <param name="plan">The plan.</param>
    public static bool HasPlaceholderPrice(this ContentItem plan)
        => plan is not null &&
            plan.TryGet<SubscriptionPart>(out var subscription) &&
            subscription.PlaceholderPrice is { } placeholder &&
            plan.TryGet<ProductPart>(out var product) &&
            product.Price == placeholder &&
            !(plan.TryGet<ProductPricePart>(out var pricing) && pricing.Prices is { Count: > 0 });
}
