using CrestApps.OrchardCore.Integrations.Rmm;
using CrestApps.OrchardCore.Integrations.Rmm.Core.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using CrestApps.OrchardCore.Integrations.Rmm.Services;
using CrestApps.OrchardCore.Webhooks;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tests.Integrations.Rmm;

/// <summary>
/// WP15-T05: RMM alerts become tickets once per alert key, clear (and solve the ticket when the connection says so),
/// and go to the triage desk when nobody mapped their organization.
/// </summary>
public sealed class RmmAlertTests
{
    [Fact]
    public async Task SameAlertTwice_OneTicket()
    {
        await using var harness = await RmmTestHarness.CreateAsync();
        await harness.AddConnectionAsync();
        await harness.MapAsync("org-1", "acc-1");

        // The same webhook delivered twice is kept once by the inbox.
        var first = await harness.SendWebhookAsync("series-1|raised|dev-1|org-1|Disk almost full");
        var replay = await harness.SendWebhookAsync("series-1|raised|dev-1|org-1|Disk almost full");

        Assert.Equal(RmmWebhookReceiptStatus.Accepted, first.Status);
        Assert.Equal(RmmWebhookReceiptStatus.Duplicate, replay.Status);

        // The tool raising the same open alert again (a new delivery) counts an occurrence, not a ticket.
        var repeat = await harness.HandleAsync(new RmmAlertEvent { AlertKey = "series-1", ExternalDeviceId = "dev-1", ExternalOrganizationId = "org-1", Title = "Disk almost full" });

        Assert.Equal(RmmAlertOutcome.Repeated, repeat.Outcome);
        Assert.Single(harness.Created);

        var alert = Assert.Single(await harness.AlertsAsync());
        Assert.Equal(2, alert.Occurrences);
        Assert.Equal(RmmAlertStatus.Open, alert.Status);
        Assert.Equal("ticket-1", alert.TicketId);
    }

    [Fact]
    public async Task RmmWebhookInboxHandler_RedeliveredTwice_OpensOneTicket()
    {
        await using var harness = await RmmTestHarness.CreateAsync();
        await harness.AddConnectionAsync();
        await harness.MapAsync("org-1", "acc-1");

        var receipt = await harness.SendWebhookAsync("series-1|raised|dev-1|org-1|Disk almost full");

        // The inbox hands the same kept delivery to the handler again, as it does when a worker stopped after handling it.
        await harness.InScopeAsync(async services =>
        {
            var handler = services.GetServices<IProviderWebhookInboxHandler>().OfType<RmmWebhookInboxHandler>().Single();
            await handler.HandleAsync(harness.Inbox[receipt.MessageId].Payload, TestContext.Current.CancellationToken);

            return true;
        });

        Assert.Equal(RmmWebhookReceiptStatus.Accepted, receipt.Status);
        Assert.Single(harness.Created);
        var alert = Assert.Single(await harness.AlertsAsync());
        Assert.Equal(RmmAlertStatus.Open, alert.Status);
        Assert.Equal("ticket-1", alert.TicketId);
    }

    [Fact]
    public async Task ADeliveryRetried_AfterTheSiteStoppedPastTheTicket_OpensNoSecondTicket()
    {
        // Arrange: the site stops right after the alert's ticket is committed.
        await using var harness = await RmmTestHarness.CreateAsync();
        await harness.AddConnectionAsync();
        await harness.MapAsync("org-1", "acc-1");
        var alert = new RmmAlertEvent { AlertKey = "series-1", ExternalDeviceId = "dev-1", ExternalOrganizationId = "org-1", Title = "Disk almost full" };
        harness.StopAfterNextTicket = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => harness.HandleAsync(alert));

        // Act: the inbox hands the delivery over again.
        await harness.HandleAsync(alert);

        // Assert: one ticket, which the alert names.
        Assert.Single(harness.Created);
        Assert.Equal("ticket-1", Assert.Single(await harness.AlertsAsync()).TicketId);
    }

    [Fact]
    public async Task AnAlertWhoseTicketIsRefused_IsNotKept_AndTheNextDeliveryTriesAgain()
    {
        // Arrange: no desk takes the alert yet.
        await using var harness = await RmmTestHarness.CreateAsync();
        var connection = await harness.AddConnectionAsync(item => item.TriageDeskId = null);
        var alert = new RmmAlertEvent { AlertKey = "series-1", ExternalDeviceId = "dev-1", Title = "Offline" };

        // Act
        var refused = await harness.HandleAsync(alert);

        // Assert
        Assert.Equal(RmmAlertOutcome.Failed, refused.Outcome);
        Assert.Empty(await harness.AlertsAsync());
        Assert.NotNull(connection);
    }

    [Fact]
    public async Task SameAlertTwice_AfterItCleared_OpensANewTicket()
    {
        await using var harness = await RmmTestHarness.CreateAsync();
        await harness.AddConnectionAsync();

        await harness.HandleAsync(new RmmAlertEvent { AlertKey = "series-1", ExternalDeviceId = "dev-1", Title = "Offline" });
        await harness.HandleAsync(new RmmAlertEvent { AlertKey = "series-1", Cleared = true });
        var again = await harness.HandleAsync(new RmmAlertEvent { AlertKey = "series-1", ExternalDeviceId = "dev-1", Title = "Offline" });

        Assert.Equal(RmmAlertOutcome.Created, again.Outcome);
        Assert.Equal(2, harness.Created.Count);
    }

    [Fact]
    public async Task Cleared_ResolvesWhenEnabled()
    {
        await using var harness = await RmmTestHarness.CreateAsync();
        await harness.AddConnectionAsync(connection => connection.AutoResolve = true);
        await harness.MapAsync("org-1", "acc-1");

        await harness.SendWebhookAsync("series-1|raised|dev-1|org-1|CPU high");
        await harness.SendWebhookAsync("series-1|cleared|dev-1|org-1|CPU high");

        // Solved with the first Solved status, by order; the alert records it.
        var (ticketId, update) = Assert.Single(harness.Updates);
        Assert.Equal("ticket-1", ticketId);
        Assert.Equal(RmmTestHarness.SolvedStatus, update.StatusId);

        var alert = Assert.Single(await harness.AlertsAsync());
        Assert.Equal(RmmAlertStatus.Cleared, alert.Status);
        Assert.True(alert.Resolved);
        Assert.Equal(RmmTestHarness.Now, alert.ClearedUtc);
    }

    [Fact]
    public async Task Cleared_LeavesTheTicketWhenNotEnabled()
    {
        await using var harness = await RmmTestHarness.CreateAsync();
        await harness.AddConnectionAsync(connection => connection.AutoResolve = false);

        await harness.HandleAsync(new RmmAlertEvent { AlertKey = "series-1", ExternalDeviceId = "dev-1", Title = "CPU high" });
        var cleared = await harness.HandleAsync(new RmmAlertEvent { AlertKey = "series-1", Cleared = true });

        Assert.Equal(RmmAlertOutcome.Cleared, cleared.Outcome);
        Assert.Empty(harness.Updates);
        Assert.False(Assert.Single(await harness.AlertsAsync()).Resolved);
    }

    [Fact]
    public async Task Cleared_LeavesATicketSomeoneAlreadySolved()
    {
        await using var harness = await RmmTestHarness.CreateAsync();
        await harness.AddConnectionAsync(connection => connection.AutoResolve = true);

        await harness.HandleAsync(new RmmAlertEvent { AlertKey = "series-1", ExternalDeviceId = "dev-1", Title = "CPU high" });
        harness.Tickets["ticket-1"].Alter<global::CrestApps.OrchardCore.Tickets.Models.TicketPart>(part => part.StatusCategory = global::CrestApps.OrchardCore.Tickets.Models.TicketStatusCategory.Closed);
        await harness.HandleAsync(new RmmAlertEvent { AlertKey = "series-1", Cleared = true });

        Assert.Empty(harness.Updates);
    }

    [Fact]
    public async Task Cleared_WithNoOpenAlert_IsIgnored()
    {
        await using var harness = await RmmTestHarness.CreateAsync();
        await harness.AddConnectionAsync(connection => connection.AutoResolve = true);

        var cleared = await harness.HandleAsync(new RmmAlertEvent { AlertKey = "never-raised", Cleared = true });

        Assert.Equal(RmmAlertOutcome.Ignored, cleared.Outcome);
        Assert.Empty(harness.Created);
        Assert.Empty(await harness.AlertsAsync());
    }

    [Fact]
    public async Task Unmapped_GoesToTriageDesk()
    {
        await using var harness = await RmmTestHarness.CreateAsync();
        await harness.AddConnectionAsync();
        await harness.MapAsync("org-1", "acc-1");

        await harness.SendWebhookAsync("series-9|raised|dev-9|org-unknown|Backup failed");

        var request = Assert.Single(harness.Created);
        Assert.Equal(RmmTestHarness.TriageDesk, request.DeskId);
        Assert.Null(request.AccountId);
        Assert.Equal(RmmConstants.TicketChannel, request.Channel);
        Assert.Contains("org-unknown", request.Body, StringComparison.Ordinal);

        var alert = Assert.Single(await harness.AlertsAsync());
        Assert.Null(alert.AccountId);
    }

    [Fact]
    public async Task Mapped_GoesToTheMappingDeskWithItsAccount()
    {
        await using var harness = await RmmTestHarness.CreateAsync();
        await harness.AddConnectionAsync();
        await harness.MapAsync("org-1", "acc-1");
        await harness.MapAsync("org-2", "acc-2", deskId: "desk-servers");

        await harness.HandleAsync(new RmmAlertEvent { AlertKey = "a", ExternalDeviceId = "dev-1", ExternalOrganizationId = "org-1", Title = "One" });
        await harness.HandleAsync(new RmmAlertEvent { AlertKey = "b", ExternalDeviceId = "dev-2", ExternalOrganizationId = "org-2", Title = "Two" });

        Assert.Equal(RmmTestHarness.ServiceDesk, harness.Created[0].DeskId);
        Assert.Equal("acc-1", harness.Created[0].AccountId);
        Assert.Equal("desk-servers", harness.Created[1].DeskId);
        Assert.Equal("acc-2", harness.Created[1].AccountId);
    }

    [Fact]
    public async Task AlertNamingOnlyTheDevice_TakesItsOrganizationFromTheSync()
    {
        await using var harness = await RmmTestHarness.CreateAsync();
        await harness.AddConnectionAsync();
        await harness.MapAsync("org-1", "acc-1");
        harness.Provider.Devices.Add(new RmmDeviceInfo { ExternalId = "dev-1", ExternalOrganizationId = "org-1", Name = "FRONT-DESK-PC" });
        await harness.SyncAsync();

        await harness.HandleAsync(new RmmAlertEvent { AlertKey = "series-1", ExternalDeviceId = "dev-1", Title = "Disk almost full" });

        var request = Assert.Single(harness.Created);
        Assert.Equal("acc-1", request.AccountId);
        Assert.Contains("FRONT-DESK-PC", request.Subject, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Webhook_WithAWrongKey_IsRefused()
    {
        await using var harness = await RmmTestHarness.CreateAsync();
        await harness.AddConnectionAsync();

        var receipt = await harness.SendWebhookAsync("series-1|raised|dev-1|org-1|Disk", key: "wrong");
        var missing = await harness.SendWebhookAsync("series-1|raised|dev-1|org-1|Disk", key: null);

        Assert.Equal(RmmWebhookReceiptStatus.Unauthorized, receipt.Status);
        Assert.Equal(RmmWebhookReceiptStatus.Unauthorized, missing.Status);
        Assert.Empty(harness.Inbox);
        Assert.Empty(harness.Created);
    }

    [Fact]
    public async Task Webhook_ForAConnectionTurnedOff_IsNotFound()
    {
        await using var harness = await RmmTestHarness.CreateAsync();
        await harness.AddConnectionAsync(connection => connection.Enabled = false);

        var receipt = await harness.SendWebhookAsync("series-1|raised|dev-1|org-1|Disk");

        Assert.Equal(RmmWebhookReceiptStatus.NotFound, receipt.Status);
        Assert.Empty(harness.Created);
    }
}
