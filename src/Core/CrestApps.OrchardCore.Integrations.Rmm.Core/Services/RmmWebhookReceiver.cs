using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using CrestApps.OrchardCore.Integrations.Rmm.Services;
using CrestApps.OrchardCore.Webhooks;
using CrestApps.OrchardCore.Webhooks.Models;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Integrations.Rmm.Core.Services;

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
    private readonly IProviderWebhookInbox _inbox;
    private readonly IDataConnectionResolver _dataConnections;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="RmmWebhookReceiver"/> class.
    /// </summary>
    public RmmWebhookReceiver(
        RmmConnectionStore connections,
        IEnumerable<IRmmProvider> providers,
        IEnumerable<IWebhookSignatureValidator> validators,
        ILogger<RmmWebhookReceiver> logger,
        IProviderWebhookInbox inbox = null,
        IDataConnectionResolver dataConnections = null)
    {
        _connections = connections;
        _providers = providers;
        _validators = validators;
        _inbox = inbox;
        _dataConnections = dataConnections;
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

        if (_inbox is null)
        {
            _logger.LogError("The provider webhook inbox is not registered, so an RMM webhook could not be stored.");

            return new RmmWebhookReceipt(RmmWebhookReceiptStatus.Unavailable);
        }

        try
        {
            var acceptance = await _inbox.AcceptAsync(
                new ProviderWebhookInboxDelivery
                {
                    ProviderName = RmmConstants.WebhookProviderName,
                    DeliveryId = connection.ItemId + ":" + (provider.DeliveryId(body) ?? Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(body ?? string.Empty)))),
                    HandlerName = RmmConstants.WebhookHandlerName,
                    Payload = RmmWebhookEnvelope.Write(connection.ItemId, body),

                    // The signed alert time, so a replayed webhook older than the _inbox's freshness window is refused.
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

        var resolution = await _dataConnections.ResolveForAsync(connection.DataConnectionId, [DataConnectorConstants.Connectors.HttpApi], cancellationToken);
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
