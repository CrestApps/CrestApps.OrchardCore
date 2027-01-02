using System.Text.Json;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.Webhooks;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.AccountingSync.Core.Services;

/// <summary>
/// Handles a webhook of an accounting package accepted into the provider inbox: reads the changes it tells of and queues
/// a payment check for each change about a payment or an invoice. Checks are keyed by the change, and each payment is
/// recorded on an invoice once, so a delivery handled twice records nothing twice.
/// </summary>
public sealed class AccountingWebhookInboxHandler : IProviderWebhookInboxHandler
{
    private readonly IEnumerable<IAccountingProvider> _providers;
    private readonly IAccountingSyncService _syncService;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AccountingWebhookInboxHandler"/> class.
    /// </summary>
    public AccountingWebhookInboxHandler(
        IEnumerable<IAccountingProvider> providers,
        IAccountingSyncService syncService,
        ILogger<AccountingWebhookInboxHandler> logger)
    {
        _providers = providers;
        _syncService = syncService;
        _logger = logger;
    }

    /// <inheritdoc/>
    public string TechnicalName
        => AccountingSyncConstants.WebhookHandlerName;

    /// <inheritdoc/>
    public WebhookHandlerReplaySafety ReplaySafety
        => WebhookHandlerReplaySafety.GuardedByDurableStore;

    /// <inheritdoc/>
    public async Task HandleAsync(string payload, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(payload);

        var envelope = JsonSerializer.Deserialize<AccountingWebhookEnvelope>(payload, JsonSerializerOptions.Web);

        if (envelope is null || string.IsNullOrEmpty(envelope.Provider))
        {
            throw new InvalidDataException("The accounting webhook payload could not be read.");
        }

        var provider = _providers.FirstOrDefault(provider => string.Equals(provider.Name, envelope.Provider, StringComparison.Ordinal));

        if (provider is null)
        {
            if (_logger.IsEnabled(LogLevel.Warning))
            {
                _logger.LogWarning("Ignored an accounting webhook of {Provider}, which is not enabled.", envelope.Provider.SanitizeLogValue());
            }

            return;
        }

        foreach (var change in provider.ReadWebhook(envelope.Body ?? string.Empty))
        {
            if (change.Kind is AccountingSyncConstants.ChangeKinds.Payment or AccountingSyncConstants.ChangeKinds.Invoice)
            {
                await _syncService.ImportPaymentsAsync(provider.Name, change, cancellationToken);
            }
        }
    }
}
