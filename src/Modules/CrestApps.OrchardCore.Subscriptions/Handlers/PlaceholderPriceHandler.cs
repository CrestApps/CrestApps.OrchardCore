using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;

namespace CrestApps.OrchardCore.Subscriptions.Handlers;

/// <summary>
/// Forgets the example price a plan came with once the store gives it another one, so returning to the same amount later
/// is a decision too.
/// </summary>
internal sealed class PlaceholderPriceHandler : ContentPartHandler<SubscriptionPart>
{
    /// <inheritdoc/>
    public override Task PublishingAsync(PublishContentContext context, SubscriptionPart part)
    {
        if (part.PlaceholderPrice is not null && !part.ContentItem.HasPlaceholderPrice())
        {
            part.PlaceholderPrice = null;
            part.Apply();
        }

        return Task.CompletedTask;
    }
}
