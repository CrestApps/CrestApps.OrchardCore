using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Models;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Subscriptions.Drivers;

/// <summary>
/// Shows on the page of an agreement the e-mails that are planned and were sent about it.
/// </summary>
internal sealed class SubscriptionFollowUpsDisplayDriver : DisplayDriver<SubscriptionAgreement>
{
    /// <inheritdoc/>
    public override IDisplayResult Display(SubscriptionAgreement agreement, BuildDisplayContext context)
        => View("SubscriptionFollowUps", agreement).Location(SubscriptionConstants.AgreementDetailDisplayType, "Content:10");
}
