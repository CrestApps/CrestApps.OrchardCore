using CrestApps.OrchardCore.Integrations.Rmm.Core.Services;
using CrestApps.OrchardCore.Webhooks;
using CrestApps.OrchardCore.Webhooks.Models;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Integrations.Rmm;

/// <summary>
/// An RMM webhook hands its signed alert time to the provider webhook inbox, and a delivery the inbox finds stale is
/// refused (security gap G8).
/// </summary>
public sealed class RmmWebhookFreshnessTests
{
    [Fact]
    public async Task TheAlertTime_GoesToTheInbox()
    {
        await using var harness = await RmmTestHarness.CreateAsync();
        await harness.AddConnectionAsync();

        var receipt = await harness.SendWebhookAsync("series-1|raised|dev-1|org-1|Disk almost full|2026-12-14T14:30:00Z");

        Assert.Equal(RmmWebhookReceiptStatus.Accepted, receipt.Status);
        Assert.Equal(new DateTime(2026, 12, 14, 14, 30, 0, DateTimeKind.Utc), Assert.Single(harness.Inbox.Values).OccurredUtc);
    }

    [Fact]
    public async Task ADeliveryTheInboxFindsStale_IsRefused()
    {
        var inbox = new Mock<IProviderWebhookInbox>();
        inbox.Setup(value => value.AcceptAsync(It.IsAny<ProviderWebhookInboxDelivery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ProviderWebhookInboxAcceptanceResult { Status = ProviderWebhookInboxAcceptanceStatus.Stale });
        await using var harness = await RmmTestHarness.CreateAsync(services => services.AddSingleton(inbox.Object));
        await harness.AddConnectionAsync();

        var receipt = await harness.SendWebhookAsync("series-1|raised|dev-1|org-1|Disk almost full|2026-11-01T00:00:00Z");

        Assert.Equal(RmmWebhookReceiptStatus.Stale, receipt.Status);
        Assert.Empty(await harness.AlertsAsync());
    }
}
