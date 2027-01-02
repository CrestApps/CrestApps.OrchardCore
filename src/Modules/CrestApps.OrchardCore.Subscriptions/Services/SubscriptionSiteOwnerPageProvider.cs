using System.Security.Claims;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using Microsoft.AspNetCore.Routing;

namespace CrestApps.OrchardCore.Subscriptions.Services;

/// <summary>
/// Sends the buyer of a suspended site to the page where they pay for it, or to their subscriptions when nothing is owed.
/// </summary>
internal sealed class SubscriptionSiteOwnerPageProvider : IChildTenantOwnerPageProvider
{
    private readonly ISubscriptionManager _subscriptions;
    private readonly SubscriptionPaymentPages _pages;
    private readonly SiteUrlGenerator _urls;

    public SubscriptionSiteOwnerPageProvider(
        ISubscriptionManager subscriptions,
        SubscriptionPaymentPages pages,
        SiteUrlGenerator urls)
    {
        _subscriptions = subscriptions;
        _pages = pages;
        _urls = urls;
    }

    /// <inheritdoc/>
    public async Task<ChildTenantOwnerPage> FindAsync(RecordRef owner, ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        var userId = user?.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userId) ||
            !string.Equals(owner.Kind, SubscriptionConstants.RecordKind, StringComparison.OrdinalIgnoreCase) ||
            await _subscriptions.FindByIdAsync(owner.Id, cancellationToken) is not { } subscription ||
            subscription.OwnerKind == CustomerOwnerKind.Guest ||
            !string.Equals(subscription.OwnerId, userId, StringComparison.Ordinal))
        {
            return null;
        }

        return SubscriptionCardService.IsPaymentDue(subscription) && await _pages.FindUrlAsync(subscription, cancellationToken) is { } payUrl
            ? new ChildTenantOwnerPage(payUrl, BringsItBack: true)
            : new ChildTenantOwnerPage(await _urls.GetUrlAsync(SubscriptionRouteNames.AccountSubscriptions, null), BringsItBack: false);
    }
}
