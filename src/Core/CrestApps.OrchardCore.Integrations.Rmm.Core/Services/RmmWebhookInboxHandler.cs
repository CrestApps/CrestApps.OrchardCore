using CrestApps.OrchardCore.Integrations.Rmm.Services;
using CrestApps.OrchardCore.Webhooks;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Integrations.Rmm.Core.Services;

/// <summary>
/// Acts on an RMM webhook stored in the provider webhook inbox: the provider reads the body, and the alert service opens,
/// repeats or clears the alert. Replaying it converges: an alert is kept once per open alert key, under a lock.
/// </summary>
public sealed class RmmWebhookInboxHandler : IProviderWebhookInboxHandler
{
    private readonly RmmConnectionStore _connections;
    private readonly IEnumerable<IRmmProvider> _providers;
    private readonly IRmmAlertService _alerts;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="RmmWebhookInboxHandler"/> class.
    /// </summary>
    public RmmWebhookInboxHandler(RmmConnectionStore connections, IEnumerable<IRmmProvider> providers, IRmmAlertService alerts, ILogger<RmmWebhookInboxHandler> logger)
    {
        _connections = connections;
        _providers = providers;
        _alerts = alerts;
        _logger = logger;
    }

    /// <inheritdoc/>
    public string TechnicalName => RmmConstants.WebhookHandlerName;

    /// <inheritdoc/>
    public WebhookHandlerReplaySafety ReplaySafety => WebhookHandlerReplaySafety.GuardedByDurableStore;

    /// <inheritdoc/>
    public async Task HandleAsync(string payload, CancellationToken cancellationToken = default)
    {
        var envelope = RmmWebhookEnvelope.Read(payload);

        if (envelope is null
            || await _connections.FindByIdAsync(envelope.ConnectionId, cancellationToken) is not { } connection
            || _providers.FirstOrDefault(provider => string.Equals(provider.Name, connection.Provider, StringComparison.OrdinalIgnoreCase)) is not { } provider)
        {
            return;
        }

        if (provider.ReadWebhook(envelope.Body) is not { } alert)
        {
            return;
        }

        var result = await _alerts.HandleAsync(connection, alert, cancellationToken);

        if (result.Outcome == RmmAlertOutcome.Failed)
        {
            // Thrown so the inbox retries the delivery later.
            _logger.LogWarning("An RMM alert of connection {Connection} failed: {Error}", connection.ItemId, result.Error);

            throw new InvalidOperationException(result.Error);
        }
    }
}
