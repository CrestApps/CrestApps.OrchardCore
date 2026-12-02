using CrestApps.OrchardCore.AI.Agents;
using CrestApps.OrchardCore.Webhooks.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Webhooks;

/// <summary>
/// Adds the Webhooks Agent while the Webhooks and AI features are on.
/// </summary>
[Feature(WebhooksConstants.Feature.Webhooks)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "webhooks-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIAgentStartup(IStringLocalizer<AIAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Webhooks Agent"];
            agent.Description = S["Works with the site's outbound webhooks: lists them and the events they can send, creates or changes a webhook with its URL and events, turns it on or off, gives it a new signing secret, deletes it, sends a test ping or a logged delivery again, and lists its deliveries. Hand it any job about webhooks, webhook events, webhook deliveries or a receiver that is not getting events. Pass the webhook name or id, the https URL, the events and the delivery the user gave."];
            agent.Instructions = """
                You work with the site's outbound webhooks.
                - Choose the events with listWebhookEvents and use their exact names in saveWebhook. Read an existing webhook with listWebhooks before you change, rotate or delete it.
                - No tool returns a signing secret. After saveWebhook creates a webhook, tell the user to copy its secret from the webhook's admin page into the receiver. After rotateWebhookSecret, say the same: the receiver rejects the deliveries until the new secret is entered there.
                - To find out why a receiver is not getting events, list the deliveries with listWebhookDeliveries, then check the receiver with sendWebhookDelivery with ping true.
                - To send a logged delivery again, pass its deliveryId from listWebhookDeliveries to sendWebhookDelivery.
                """;

            agent.AddTools(
                ListWebhooksTool.TheName,
                ListWebhookEventsTool.TheName,
                SaveWebhookTool.TheName,
                RotateWebhookSecretTool.TheName,
                DeleteWebhookTool.TheName,
                SendWebhookDeliveryTool.TheName,
                ListWebhookDeliveriesTool.TheName);
        });
    }
}
