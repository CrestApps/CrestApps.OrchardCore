using System.Text.Json;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Modules.Webhooks.AI;
using CrestApps.OrchardCore.Webhooks;
using CrestApps.OrchardCore.Webhooks.Core.Models;
using CrestApps.OrchardCore.Webhooks.Core.Services;
using CrestApps.OrchardCore.Webhooks.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Modules.Webhooks;

/// <summary>
/// The webhooks admin page checks, adds, saves, re-keys, pings and deletes a webhook through
/// <see cref="WebhookSubscriptionCommands"/>. These tests pin what the page did before the code moved there: each field
/// refused with its message in the page's order, only known events kept, a new secret only when added or re-keyed, a
/// ping logged and sent at once, and a delete that removes the webhook and only its own deliveries.
/// </summary>
public sealed class WebhookSubscriptionCommandsTests
{
    private readonly WebhookToolHarness _harness = new();

    /// <summary>
    /// A form with every problem is refused on each field, in the page's order.
    /// </summary>
    [Fact]
    public void Validate_RefusesEachProblemOnItsField_InThePagesOrder()
    {
        // Act
        var errors = Commands().Validate(new WebhookSubscriptionInput { Name = "  ", Url = "http://erp.example.com/hooks", Events = ["order.unknown"] });

        // Assert
        Assert.Equal(
            [
                new WebhookSubscriptionError("Name", "Name the webhook, such as the system it feeds."),
                new WebhookSubscriptionError("Url", "Enter the full https:// address events are posted to."),
                new WebhookSubscriptionError("Events", "Choose the events to send, or all of them."),
            ],
            errors);
    }

    /// <summary>
    /// A named webhook to an https address with a known event, or with all events, passes.
    /// </summary>
    [Theory]
    [InlineData(false, "order.paid")]
    [InlineData(true, null)]
    public void Validate_AcceptsAKnownEventOrAllEvents(bool allEvents, string eventName)
    {
        // Act
        var errors = Commands().Validate(new WebhookSubscriptionInput
        {
            Name = "ERP",
            Url = "https://erp.example.com/hooks",
            AllEvents = allEvents,
            Events = eventName is null ? [] : ["order.unknown", eventName],
        });

        // Assert
        Assert.Empty(errors);
    }

    /// <summary>
    /// Plain http to this machine is refused in production and accepted while developing.
    /// </summary>
    [Theory]
    [InlineData("Production", false)]
    [InlineData("Development", true)]
    public void Validate_AllowsPlainHttpToThisMachineOnlyWhileDeveloping(string environment, bool accepted)
    {
        // Act
        var errors = Commands(environment).Validate(new WebhookSubscriptionInput { Name = "Local", Url = "http://localhost:8080/hook", AllEvents = true });

        // Assert
        Assert.Equal(accepted, errors.Count == 0);
    }

    /// <summary>
    /// A new webhook gets a signing secret, the trimmed name and address, the known events once each, and is saved.
    /// </summary>
    [Fact]
    public async Task CreateAsync_AddsTheWebhookWithANewSecret_AndOnlyKnownEvents()
    {
        // Act
        var webhook = await Commands().CreateAsync(new WebhookSubscriptionInput
        {
            Name = "  ERP  ",
            Url = " https://erp.example.com/hooks ",
            IsEnabled = false,
            Events = ["order.paid", "order.unknown", "order.paid", "order.created"],
        });

        // Assert
        Assert.Same(webhook, _harness.Subscriptions[webhook.ItemId]);
        Assert.False(string.IsNullOrEmpty(webhook.ProtectedSecret));
        Assert.Equal(("ERP", "https://erp.example.com/hooks", false), (webhook.Name, webhook.Url, webhook.IsEnabled));
        Assert.Equal(["order.paid", "order.created"], webhook.Events);
        Assert.Equal((WebhookToolHarness.Now, WebhookToolHarness.Now), (webhook.CreatedUtc, webhook.ModifiedUtc));
    }

    /// <summary>
    /// A webhook for all events keeps the all-events marker only.
    /// </summary>
    [Fact]
    public async Task CreateAsync_ForAllEvents_KeepsTheAllEventsMarker()
    {
        // Act
        var webhook = await Commands().CreateAsync(new WebhookSubscriptionInput { Name = "ERP", Url = "https://erp.example.com/hooks", AllEvents = true, Events = ["order.paid"] });

        // Assert
        Assert.Equal([WebhookEvents.All], webhook.Events);
    }

    /// <summary>
    /// A saved webhook keeps its signing secret.
    /// </summary>
    [Fact]
    public async Task UpdateAsync_SavesTheFields_AndKeepsTheSecret()
    {
        // Arrange
        var webhook = _harness.AddWebhook();
        var secret = webhook.ProtectedSecret;

        // Act
        await Commands().UpdateAsync(webhook, new WebhookSubscriptionInput { Name = "Billing", Url = "https://billing.example.com/hooks", Events = ["order.created"] });

        // Assert
        Assert.Equal(("Billing", "https://billing.example.com/hooks", secret), (webhook.Name, webhook.Url, webhook.ProtectedSecret));
        Assert.Equal(["order.created"], webhook.Events);
        Assert.Equal(WebhookToolHarness.Now, webhook.ModifiedUtc);
        Assert.Same(webhook, _harness.Subscriptions[webhook.ItemId]);
    }

    /// <summary>
    /// Re-keying a webhook gives it a new secret and saves it.
    /// </summary>
    [Fact]
    public async Task RotateSecretAsync_GivesANewSecret()
    {
        // Arrange
        var webhook = _harness.AddWebhook();
        var secret = webhook.ProtectedSecret;

        // Act
        await Commands().RotateSecretAsync(webhook);

        // Assert
        Assert.NotEqual(secret, webhook.ProtectedSecret);
        Assert.Equal(WebhookToolHarness.Now, webhook.ModifiedUtc);
    }

    /// <summary>
    /// A ping is logged for the webhook as a pending ping delivery, then sent at once.
    /// </summary>
    [Fact]
    public async Task PingAsync_LogsAPingDelivery_AndSendsItAtOnce()
    {
        // Arrange
        var webhook = _harness.AddWebhook();

        // Act
        var delivery = await Commands().PingAsync(webhook, TestContext.Current.CancellationToken);

        // Assert
        Assert.Same(delivery, _harness.Deliveries[delivery.ItemId]);
        Assert.Equal(("w1", WebhookEvents.Ping, WebhookToolHarness.Now), (delivery.SubscriptionId, delivery.EventName, delivery.CreatedUtc));
        Assert.StartsWith("evt_", delivery.EventId, StringComparison.Ordinal);
        Assert.Equal(WebhookDeliveryStatus.Delivered, delivery.Status);
        Assert.Equal("https://erp.example.com/hooks", Assert.Single(_harness.Sent).Url);

        using var payload = JsonDocument.Parse(delivery.Payload);
        Assert.Equal(WebhookEvents.Ping, payload.RootElement.GetProperty("event").GetString());
        Assert.Equal("w1", payload.RootElement.GetProperty("data").GetProperty("webhookId").GetString());
    }

    /// <summary>
    /// Deleting a webhook removes it and its own deliveries; another webhook and its deliveries stay.
    /// </summary>
    [Fact]
    public async Task DeleteAsync_RemovesTheWebhookAndOnlyItsDeliveries()
    {
        // Arrange
        var webhook = _harness.AddWebhook("w1");
        _harness.AddWebhook("w2");
        _harness.AddDelivery("d1", "w1", WebhookDeliveryStatus.Delivered);
        _harness.AddDelivery("d2", "w1", WebhookDeliveryStatus.Failed);
        _harness.AddDelivery("d3", "w2", WebhookDeliveryStatus.Delivered);

        // Act
        await Commands().DeleteAsync(webhook, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["w2"], _harness.Subscriptions.Keys);
        Assert.Equal(["d3"], _harness.Deliveries.Keys);
    }

    /// <summary>
    /// Deleting a webhook clears up to a thousand deliveries at once, as the page did; the rest go with the log's old
    /// entries.
    /// </summary>
    [Fact]
    public async Task DeleteAsync_ClearsUpToAThousandDeliveries()
    {
        // Arrange
        var deliveries = new Mock<IWebhookDeliveryStore>();
        var subscriptions = new Mock<IWebhookSubscriptionStore>();
        var commands = new WebhookSubscriptionCommands(subscriptions.Object, deliveries.Object, _harness.Dispatcher, Mock.Of<IWebhookEventCatalog>(), Environment("Production"), Mock.Of<IClock>(), new PassThroughStringLocalizer<WebhookSubscriptionCommands>());
        var webhook = new WebhookSubscription { ItemId = "w1" };

        // Act
        await commands.DeleteAsync(webhook, TestContext.Current.CancellationToken);

        // Assert
        subscriptions.Verify(store => store.DeleteAsync(webhook, It.IsAny<CancellationToken>()), Times.Once);
        deliveries.Verify(store => store.DeleteBySubscriptionAsync("w1", 1000, It.IsAny<CancellationToken>()), Times.Once);
    }

    private WebhookSubscriptionCommands Commands(string environment = null)
    {
        var services = _harness.Build();

        if (environment is null)
        {
            return services.GetRequiredService<WebhookSubscriptionCommands>();
        }

        return new WebhookSubscriptionCommands(
            services.GetRequiredService<IWebhookSubscriptionStore>(),
            services.GetRequiredService<IWebhookDeliveryStore>(),
            _harness.Dispatcher,
            services.GetRequiredService<IWebhookEventCatalog>(),
            Environment(environment),
            services.GetRequiredService<IClock>(),
            new PassThroughStringLocalizer<WebhookSubscriptionCommands>());
    }

    private static IHostEnvironment Environment(string name)
    {
        var environment = new Mock<IHostEnvironment>();
        environment.SetupGet(value => value.EnvironmentName).Returns(name);

        return environment.Object;
    }
}
