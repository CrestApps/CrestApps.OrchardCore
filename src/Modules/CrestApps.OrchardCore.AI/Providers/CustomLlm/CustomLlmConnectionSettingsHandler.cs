using System.Text.Json;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.DataProtection;

namespace CrestApps.OrchardCore.AI.Providers.CustomLlm;

/// <summary>
/// Checks that the address and the API key of a custom LLM connection can be read, and protects the key, before the
/// connection is saved. Register it after the handlers that copy the values of a recipe onto the connection, so it sees
/// what they copied.
/// </summary>
internal sealed class CustomLlmConnectionSettingsHandler : CatalogEntryHandlerBase<AIProviderConnection>
{
    private readonly IDataProtectionProvider _dataProtectionProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="CustomLlmConnectionSettingsHandler"/> class.
    /// </summary>
    /// <param name="dataProtectionProvider">The data protection provider.</param>
    public CustomLlmConnectionSettingsHandler(IDataProtectionProvider dataProtectionProvider)
    {
        _dataProtectionProvider = dataProtectionProvider;
    }

    /// <inheritdoc/>
    public override Task InitializingAsync(InitializingContext<AIProviderConnection> context, CancellationToken cancellationToken = default)
        => ProtectKeyAsync(context.Model);

    /// <inheritdoc/>
    public override Task UpdatingAsync(UpdatingContext<AIProviderConnection> context, CancellationToken cancellationToken = default)
        => ProtectKeyAsync(context.Model);

    private Task ProtectKeyAsync(AIProviderConnection connection)
    {
        if (!CustomLlmConnection.IsCustomLlm(connection.Source))
        {
            return Task.CompletedTask;
        }

        foreach (var (name, value) in connection.Properties?.ToArray() ?? [])
        {
            var isKey = string.Equals(name, CustomLlmConnection.ApiKeyName, StringComparison.OrdinalIgnoreCase);

            if (!isKey && !string.Equals(name, CustomLlmConnection.EndpointName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            // A key of digits may be written as a number.
            var kind = JsonSerializer.SerializeToNode(value)?.GetValueKind();

            if (kind is not (null or JsonValueKind.String) && !(isKey && kind is JsonValueKind.Number))
            {
                throw new InvalidOperationException($"The '{name}' of a custom LLM connection must be text.");
            }

            if (isKey && value?.ToString() is { } apiKey && !string.IsNullOrWhiteSpace(apiKey))
            {
                connection.Properties[name] = _dataProtectionProvider.ProtectSettingOnce(AIConstants.ConnectionProtectorName, apiKey);
            }
        }

        return Task.CompletedTask;
    }
}
