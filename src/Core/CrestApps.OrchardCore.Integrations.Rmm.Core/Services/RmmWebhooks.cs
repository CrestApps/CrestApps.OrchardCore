using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using CrestApps.OrchardCore.Integrations.Rmm.Services;
using CrestApps.OrchardCore.Webhooks;
using CrestApps.OrchardCore.Webhooks.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Integrations.Rmm.Core.Services;

/// <summary>
/// What became of a webhook an RMM tool sent.
/// </summary>
public enum RmmWebhookReceiptStatus
{
    /// <summary>The webhook was stored in the provider webhook inbox.</summary>
    Accepted,

    /// <summary>The same delivery was stored before.</summary>
    Duplicate,

    /// <summary>No connection that is on has the id.</summary>
    NotFound,

    /// <summary>The signature or key is missing or wrong.</summary>
    Unauthorized,

    /// <summary>The inbox could not store it; the tool should send it again.</summary>
    Unavailable,

    /// <summary>The alert happened outside the inbox's freshness window, so the webhook was refused as a replay.</summary>
    Stale,
}

/// <summary>
/// The result of receiving a webhook.
/// </summary>
/// <param name="Status">What became of it.</param>
/// <param name="MessageId">The inbox message to dispatch once the answer is sent.</param>
public sealed record RmmWebhookReceipt(RmmWebhookReceiptStatus Status, string MessageId = null);

/// <summary>
/// Receives an RMM tool's webhook: finds the connection, checks the signature or key against the webhook secret of its
/// data connection with the provider's validator, and stores the body in the provider webhook inbox before anything
/// acts on it. A delivery is stored once by its id (or the body's hash), so a resend is not acted on twice.
/// </summary>
public sealed class RmmWebhookReceiver
{
    private readonly RmmConnectionStore _connections;
    private readonly IEnumerable<IRmmProvider> _providers;
    private readonly IEnumerable<IWebhookSignatureValidator> _validators;
    private readonly IServiceProvider _services;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="RmmWebhookReceiver"/> class.
    /// </summary>
    public RmmWebhookReceiver(
        RmmConnectionStore connections,
        IEnumerable<IRmmProvider> providers,
        IEnumerable<IWebhookSignatureValidator> validators,
        IServiceProvider services,
        ILogger<RmmWebhookReceiver> logger)
    {
        _connections = connections;
        _providers = providers;
        _validators = validators;
        _services = services;
        _logger = logger;
    }

    /// <summary>
    /// Receives a webhook.
    /// </summary>
    /// <param name="connectionId">The connection the webhook's address names.</param>
    /// <param name="header">Reads a request header by name.</param>
    /// <param name="body">The body.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What became of it.</returns>
    public async Task<RmmWebhookReceipt> ReceiveAsync(string connectionId, Func<string, string> header, string body, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(header);

        if (string.IsNullOrEmpty(connectionId)
            || await _connections.FindByIdAsync(connectionId, cancellationToken) is not { Enabled: true } connection
            || _providers.FirstOrDefault(provider => string.Equals(provider.Name, connection.Provider, StringComparison.OrdinalIgnoreCase)) is not { } provider)
        {
            return new RmmWebhookReceipt(RmmWebhookReceiptStatus.NotFound);
        }

        if (!await IsSignedAsync(connection, provider, header(provider.SignatureHeader), body ?? string.Empty, cancellationToken))
        {
            return new RmmWebhookReceipt(RmmWebhookReceiptStatus.Unauthorized);
        }

        if (_services.GetService<IProviderWebhookInbox>() is not { } inbox)
        {
            _logger.LogError("The provider webhook inbox is not registered, so an RMM webhook could not be stored.");

            return new RmmWebhookReceipt(RmmWebhookReceiptStatus.Unavailable);
        }

        try
        {
            var acceptance = await inbox.AcceptAsync(
                new ProviderWebhookInboxDelivery
                {
                    ProviderName = RmmConstants.WebhookProviderName,
                    DeliveryId = connection.ItemId + ":" + (provider.DeliveryId(body) ?? Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(body ?? string.Empty)))),
                    HandlerName = RmmConstants.WebhookHandlerName,
                    Payload = RmmWebhookEnvelope.Write(connection.ItemId, body),

                    // The signed alert time, so a replayed webhook older than the inbox's freshness window is refused.
                    OccurredUtc = provider.ReadWebhook(body ?? string.Empty)?.OccurredUtc,
                },
                cancellationToken);

            return acceptance.Status switch
            {
                ProviderWebhookInboxAcceptanceStatus.Accepted => new RmmWebhookReceipt(RmmWebhookReceiptStatus.Accepted, acceptance.MessageId),
                ProviderWebhookInboxAcceptanceStatus.Duplicate => new RmmWebhookReceipt(RmmWebhookReceiptStatus.Duplicate),
                ProviderWebhookInboxAcceptanceStatus.Stale => new RmmWebhookReceipt(RmmWebhookReceiptStatus.Stale),
                _ => new RmmWebhookReceipt(RmmWebhookReceiptStatus.Unavailable),
            };
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Nothing was stored: the tool sends the webhook again when it gets no 2xx.
            _logger.LogError(exception, "An RMM webhook could not be stored in the provider webhook inbox.");

            return new RmmWebhookReceipt(RmmWebhookReceiptStatus.Unavailable);
        }
    }

    private async Task<bool> IsSignedAsync(RmmConnection connection, IRmmProvider provider, string signature, string body, CancellationToken cancellationToken)
    {
        var validator = _validators.FirstOrDefault(candidate => string.Equals(candidate.Scheme, provider.SignatureScheme, StringComparison.OrdinalIgnoreCase));

        if (validator is null || string.IsNullOrEmpty(signature))
        {
            return false;
        }

        var resolution = await _services.GetService<IDataConnectionResolver>().ResolveForAsync(connection.DataConnectionId, [DataConnectorConstants.Connectors.HttpApi], cancellationToken);
        var secret = resolution.Succeeded ? resolution.Context.Secrets.Get(RmmConstants.WebhookSecretName) : null;

        // No webhook secret: the connection takes no webhooks.
        return !string.IsNullOrEmpty(secret) && validator.IsValid(new WebhookSignatureValidationContext
        {
            Signature = signature.Trim(),
            Secret = secret,
            SignedContent = body,
        });
    }
}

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

/// <summary>
/// The inbox payload of an RMM webhook: the connection and the body the tool sent.
/// </summary>
internal sealed class RmmWebhookEnvelope
{
    [JsonPropertyName("connectionId")]
    public string ConnectionId { get; set; }

    [JsonPropertyName("body")]
    public string Body { get; set; }

    public static string Write(string connectionId, string body)
        => JsonSerializer.Serialize(new RmmWebhookEnvelope { ConnectionId = connectionId, Body = body });

    public static RmmWebhookEnvelope Read(string payload)
    {
        if (string.IsNullOrEmpty(payload))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<RmmWebhookEnvelope>(payload);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
