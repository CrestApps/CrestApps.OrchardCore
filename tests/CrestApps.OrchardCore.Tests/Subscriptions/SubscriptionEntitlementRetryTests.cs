using CrestApps.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Tests.Subscriptions.Fakes;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.WorkQueues;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tests.Subscriptions;

/// <summary>
/// What a plan grants is read from every source, from the version that was bought, and a grant that fails is tried again
/// until it succeeds.
/// </summary>
public sealed class SubscriptionEntitlementRetryTests
{
    private static readonly DateTime _now = new(2027, 1, 4, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task AFailedGrant_IsQueued_AndTriedUntilItSucceeds_Once()
    {
        // Arrange
        var subscription = CreateSubscription("role", "other");
        var failing = new PlantedApplier("role") { FailuresLeft = 2 };
        var other = new PlantedApplier("other");
        var clock = new TestClock(_now);
        var queue = new Mock<ILeasedWorkQueue<SubscriptionEntitlementWork>>();
        SubscriptionEntitlementWork queued = null;
        queue.Setup(value => value.EnqueueAsync(It.IsAny<SubscriptionEntitlementWork>(), It.IsAny<CancellationToken>()))
            .Callback<SubscriptionEntitlementWork, CancellationToken>((work, _) => queued = work)
            .Returns(Task.CompletedTask);

        // Act: the payment comes in, and the grant fails.
        await SubscriptionTestHandlers.Entitlements([failing, other], clock, queue.Object)
            .ChangedAsync(new SubscriptionLifecycleContext(subscription, SubscriptionStatus.Incomplete));

        // Assert: the other one is granted, and the failed one waits.
        Assert.Equal(1, other.Granted);
        Assert.Equal(0, failing.Granted);
        Assert.Equal("sub-1", queued.SubscriptionId);
        Assert.True(queued.NextAttemptUtc > _now);

        var handler = CreateWorkHandler(subscription, clock, failing, other);

        // The second failure is an error for the queue, which waits longer and tries again.
        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(queued, TestContext.Current.CancellationToken));
        Assert.Equal(LeasedWorkOutcome.Done, await handler.HandleAsync(queued, TestContext.Current.CancellationToken));
        Assert.Equal(1, failing.Granted);
        queue.Verify(value => value.EnqueueAsync(It.IsAny<SubscriptionEntitlementWork>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ARetryAfterTheAgreementEnded_TakesBack_AndGrantsNothing()
    {
        // Arrange
        var subscription = CreateSubscription("role");
        subscription.Status = SubscriptionStatus.Expired;
        subscription.CurrentPeriodEndUtc = _now.AddDays(-1);
        var applier = new PlantedApplier("role");

        // Act
        var outcome = await CreateWorkHandler(subscription, new TestClock(_now), applier)
            .HandleAsync(new SubscriptionEntitlementWork { SubscriptionId = "sub-1" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(LeasedWorkOutcome.Done, outcome);
        Assert.Equal(0, applier.Granted);
        Assert.Equal(1, applier.TakenBack);
    }

    [Fact]
    public async Task ARetryOfAnAgreementThatIsGone_IsDone()
    {
        // Act
        var outcome = await CreateWorkHandler(CreateSubscription("role"), new TestClock(_now))
            .HandleAsync(new SubscriptionEntitlementWork { SubscriptionId = "gone" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(LeasedWorkOutcome.Done, outcome);
    }

    [Fact]
    public async Task ThePlanIsReadAsItWasBought_NotAsItWasEdited()
    {
        // Arrange
        var bought = CreatePlan("v1", "Member");
        var edited = CreatePlan("v2", "Administrator");
        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(manager => manager.GetVersionAsync("v1")).ReturnsAsync(bought);
        contentManager.Setup(manager => manager.GetVersionAsync("foreign")).ReturnsAsync(new ContentItem { ContentItemId = "another", ContentItemVersionId = "foreign" });
        contentManager.Setup(manager => manager.GetAsync("plan", It.IsAny<VersionOptions>())).ReturnsAsync(edited);
        var plans = SubscriptionTestHandlers.Plans(contentManager.Object, new RoleSubscriptionEntitlementSource());

        // Act & Assert
        Assert.Equal(["Member"], await ReadRolesAsync("v1"));
        Assert.Equal(["Administrator"], await ReadRolesAsync(versionId: null));
        Assert.Equal(["Administrator"], await ReadRolesAsync("removed"));
        Assert.Equal(["Administrator"], await ReadRolesAsync("foreign"));

        async Task<IEnumerable<string>> ReadRolesAsync(string versionId)
            => (await plans.ReadEntitlementsAsync(await plans.FindAsync("plan", versionId), TestContext.Current.CancellationToken)).Select(entitlement => entitlement.Value);
    }

    [Fact]
    public async Task ASourceThatFails_DoesNotHideWhatTheOthersGrant()
    {
        // Arrange
        var broken = new Mock<ISubscriptionEntitlementSource>();
        broken.Setup(source => source.ReadAsync(It.IsAny<ContentItem>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("Broken."));
        var plans = SubscriptionTestHandlers.Plans(contentManager: null, broken.Object, new RoleSubscriptionEntitlementSource());

        // Act
        var entitlements = await plans.ReadEntitlementsAsync(CreatePlan("v1", "Member", " "), TestContext.Current.CancellationToken);

        // Assert
        var entitlement = Assert.Single(entitlements);
        Assert.Equal(SubscriptionConstants.EntitlementKinds.Role, entitlement.Kind);
        Assert.Empty(await plans.ReadEntitlementsAsync(plan: null, TestContext.Current.CancellationToken));
    }

    private static ContentItem CreatePlan(string versionId, params string[] roles)
    {
        var plan = new ContentItem { ContentItemId = "plan", ContentItemVersionId = versionId, ContentType = "Plan" };
        plan.Weld(new SubscriptionEntitlementPart { RoleNames = roles });

        return plan;
    }

    private static Subscription CreateSubscription(params string[] kinds)
        => new()
        {
            ItemId = "sub-1",
            OwnerId = "owner-1",
            Status = SubscriptionStatus.Active,
            CurrentPeriodEndUtc = _now.AddDays(20),
            Entitlements = [.. kinds.Select(kind => new SubscriptionEntitlement { Kind = kind, Value = "value" })],
        };

    private static SubscriptionEntitlementWorkHandler CreateWorkHandler(Subscription subscription, TestClock clock, params ISubscriptionEntitlementApplier[] appliers)
        => new(
            new SubscriptionManager(new InMemorySubscriptionStore(subscription), [], NullLogger<CatalogManager<Subscription>>.Instance),
            SubscriptionTestHandlers.Runner(appliers, clock));

    private sealed class PlantedApplier(string kind) : ISubscriptionEntitlementApplier
    {
        public string Kind => kind;

        public int FailuresLeft { get; set; }

        public int Granted { get; private set; }

        public int TakenBack { get; private set; }

        public Task ApplyAsync(SubscriptionEntitlementContext context)
        {
            if (FailuresLeft-- > 0)
            {
                throw new InvalidOperationException("The store is unavailable.");
            }

            Granted++;

            return Task.CompletedTask;
        }

        public Task RevokeAsync(SubscriptionEntitlementContext context)
        {
            TakenBack++;

            return Task.CompletedTask;
        }
    }
}
