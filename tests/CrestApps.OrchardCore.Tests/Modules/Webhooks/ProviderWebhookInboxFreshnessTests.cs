using CrestApps.OrchardCore.Webhooks;
using CrestApps.OrchardCore.Webhooks.Core.Models;
using CrestApps.OrchardCore.Webhooks.Core.Services;
using CrestApps.OrchardCore.Webhooks.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Modules.Webhooks;

/// <summary>
/// A delivery that says when its event happened is refused when that is older than the inbox's freshness window, which
/// never reaches past the idempotency tombstones, or too far ahead of the clock (security gap G8).
/// </summary>
public sealed class ProviderWebhookInboxFreshnessTests
{
    private static readonly DateTime _now = new(2026, 12, 14, 12, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(-71, ProviderWebhookInboxAcceptanceStatus.Accepted)]
    [InlineData(-73, ProviderWebhookInboxAcceptanceStatus.Stale)]
    [InlineData(-24 * 30, ProviderWebhookInboxAcceptanceStatus.Stale)]
    public async Task ADelivery_OlderThanTheDefaultWindow_IsRefusedAndNothingIsStored(int hoursAgo, ProviderWebhookInboxAcceptanceStatus expected)
    {
        var (inbox, store) = CreateInbox(new ProviderWebhookInboxOptions());

        var result = await inbox.AcceptAsync(Delivery(_now.AddHours(hoursAgo)), TestContext.Current.CancellationToken);

        Assert.Equal(expected, result.Status);
        store.Verify(s => s.CreateAsync(It.IsAny<ProviderWebhookInboxMessage>(), It.IsAny<CancellationToken>()), expected == ProviderWebhookInboxAcceptanceStatus.Accepted ? Times.Once() : Times.Never());
    }

    [Fact]
    public async Task ADeliveryAheadOfTheClock_IsAcceptedWithinTheSkew_AndRefusedBeyondIt()
    {
        var (inbox, _) = CreateInbox(new ProviderWebhookInboxOptions());

        var withinSkew = await inbox.AcceptAsync(Delivery(_now.AddMinutes(4)), TestContext.Current.CancellationToken);
        var beyondSkew = await inbox.AcceptAsync(Delivery(_now.AddMinutes(30), "delivery-2"), TestContext.Current.CancellationToken);

        Assert.Equal(ProviderWebhookInboxAcceptanceStatus.Accepted, withinSkew.Status);
        Assert.Equal(ProviderWebhookInboxAcceptanceStatus.Stale, beyondSkew.Status);
    }

    [Fact]
    public async Task TheWindow_NeverReachesPastTheTombstones_SoAFreshReplayIsAlwaysADuplicate()
    {
        // Thirty days asked for; the seven-day tombstones bound it.
        var (inbox, _) = CreateInbox(new ProviderWebhookInboxOptions { MaxDeliveryAgeHours = 24 * 30 });

        var sixDays = await inbox.AcceptAsync(Delivery(_now.AddDays(-6)), TestContext.Current.CancellationToken);
        var eightDays = await inbox.AcceptAsync(Delivery(_now.AddDays(-8), "delivery-2"), TestContext.Current.CancellationToken);

        Assert.Equal(ProviderWebhookInboxAcceptanceStatus.Accepted, sixDays.Status);
        Assert.Equal(ProviderWebhookInboxAcceptanceStatus.Stale, eightDays.Status);
    }

    [Fact]
    public async Task ADeliveryWithoutAnEventTime_IsAcceptedAsBefore()
    {
        var (inbox, _) = CreateInbox(new ProviderWebhookInboxOptions());

        var result = await inbox.AcceptAsync(Delivery(null), TestContext.Current.CancellationToken);

        Assert.Equal(ProviderWebhookInboxAcceptanceStatus.Accepted, result.Status);
    }

    private static ProviderWebhookInboxDelivery Delivery(DateTime? occurredUtc, string deliveryId = "delivery-1")
        => new()
        {
            ProviderName = "provider",
            DeliveryId = deliveryId,
            HandlerName = "handler",
            Payload = "{}",
            OccurredUtc = occurredUtc,
        };

    private static (ProviderWebhookInbox Inbox, Mock<IProviderWebhookInboxStore> Store) CreateInbox(ProviderWebhookInboxOptions options)
    {
        var store = new Mock<IProviderWebhookInboxStore>();
        store.Setup(s => s.CreateAsync(It.IsAny<ProviderWebhookInboxMessage>(), It.IsAny<CancellationToken>())).Returns(ValueTask.CompletedTask);
        var session = new Mock<ISession>();
        session.Setup(s => s.SaveChangesAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        var handler = new Mock<IProviderWebhookInboxHandler>();
        handler.SetupGet(h => h.TechnicalName).Returns("handler");
        handler.SetupGet(h => h.ReplaySafety).Returns(WebhookHandlerReplaySafety.GuardedByDurableStore);
        var distributedLock = new Mock<IDistributedLock>();
        distributedLock.Setup(l => l.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<TimeSpan?>())).ReturnsAsync((null, true));
        var clock = new Mock<IClock>();
        clock.SetupGet(c => c.UtcNow).Returns(_now);

        var inbox = new ProviderWebhookInbox(
            [handler.Object],
            store.Object,
            session.Object,
            distributedLock.Object,
            new DefaultWebhookProviderNameNormalizer(),
            Mock.Of<IProviderWebhookInboxScopeExecutor>(),
            clock.Object,
            Options.Create(options),
            NullLogger<ProviderWebhookInbox>.Instance);

        return (inbox, store);
    }
}
