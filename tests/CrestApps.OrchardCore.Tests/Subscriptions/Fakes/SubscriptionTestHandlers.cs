using CrestApps.OrchardCore.Subscriptions.Core.Handlers;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.WorkQueues;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Subscriptions.Fakes;

/// <summary>
/// Puts together the services that grant what subscriptions entitle to.
/// </summary>
internal static class SubscriptionTestHandlers
{
    public static EntitlementSubscriptionLifecycleHandler Entitlements(
        IEnumerable<ISubscriptionEntitlementApplier> appliers,
        IClock clock,
        ILeasedWorkQueue<SubscriptionEntitlementWork> retries = null)
        => new(Runner(appliers, clock), retries ?? Mock.Of<ILeasedWorkQueue<SubscriptionEntitlementWork>>(), clock);

    public static SubscriptionEntitlementRunner Runner(IEnumerable<ISubscriptionEntitlementApplier> appliers, IClock clock)
        => new(appliers, clock, NullLogger<SubscriptionEntitlementRunner>.Instance);

    public static SubscriptionPlanReader Plans(IContentManager contentManager = null, params ISubscriptionEntitlementSource[] sources)
        => new(contentManager ?? Mock.Of<IContentManager>(), sources, NullLogger<SubscriptionPlanReader>.Instance);
}
