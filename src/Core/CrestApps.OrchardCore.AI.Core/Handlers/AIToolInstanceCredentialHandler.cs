using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.AI.Tooling.Instances;
using CrestApps.Core.AI.Tooling.Instances.Documentation;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.AI.Core.Handlers;

/// <summary>
/// Keeps the stored credentials of a tool instance with the server they were entered for when a recipe, or other JSON,
/// updates the instance: a credential the update leaves out or blank, as an export does, stays while the instance stays on
/// its server, and is removed when the instance moves to another one. A credential given in clear text is stored protected.
/// </summary>
/// <remarks>
/// It runs after the handler of CrestApps.Core merged the JSON into the instance, so it remembers what was stored when the
/// instance was loaded. The admin editors, which update an instance without JSON, apply the same rule themselves.
/// </remarks>
public sealed class AIToolInstanceCredentialHandler : CatalogEntryHandlerBase<AIToolInstance>
{
    private readonly Dictionary<string, HttpApiRequestToolSettings> _httpSettings = new(StringComparer.Ordinal);
    private readonly Dictionary<string, AlgoliaDocumentationToolSettings> _algoliaSettings = new(StringComparer.Ordinal);
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolInstanceCredentialHandler"/> class.
    /// </summary>
    /// <param name="dataProtectionProvider">The data protection provider.</param>
    /// <param name="logger">The logger.</param>
    public AIToolInstanceCredentialHandler(
        IDataProtectionProvider dataProtectionProvider,
        ILogger<AIToolInstanceCredentialHandler> logger)
    {
        _dataProtectionProvider = dataProtectionProvider;
        _logger = logger;
    }

    /// <inheritdoc />
    public override Task LoadedAsync(LoadedContext<AIToolInstance> context, CancellationToken cancellationToken = default)
    {
        var instance = context.Model;

        if (string.IsNullOrEmpty(instance?.ItemId))
        {
            return Task.CompletedTask;
        }

        // Copies, because an editor may change the settings object of the instance itself.
        if (IsHttp(instance) && instance.TryGet<HttpApiRequestToolSettings>(out var http))
        {
            _httpSettings[instance.ItemId] = new HttpApiRequestToolSettings
            {
                BaseUrl = http.BaseUrl,
                AuthenticationType = http.AuthenticationType,
                TokenEndpoint = http.TokenEndpoint,
                ApiKey = http.ApiKey,
                BearerToken = http.BearerToken,
                Password = http.Password,
                ClientSecret = http.ClientSecret,
                DefaultHeaders = http.DefaultHeaders is null ? null : new Dictionary<string, string>(http.DefaultHeaders, StringComparer.OrdinalIgnoreCase),
            };
        }
        else if (IsAlgolia(instance) && instance.TryGet<AlgoliaDocumentationToolSettings>(out var algolia))
        {
            _algoliaSettings[instance.ItemId] = new AlgoliaDocumentationToolSettings
            {
                ApplicationId = algolia.ApplicationId,
                ApiKey = algolia.ApiKey,
            };
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task InitializingAsync(InitializingContext<AIToolInstance> context, CancellationToken cancellationToken = default)
    {
        Apply(context.Model, context.Data, storedHttp: null, storedAlgolia: null);

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task UpdatingAsync(UpdatingContext<AIToolInstance> context, CancellationToken cancellationToken = default)
    {
        var id = context.Model.ItemId ?? string.Empty;

        Apply(context.Model, context.Data, _httpSettings.GetValueOrDefault(id), _algoliaSettings.GetValueOrDefault(id));

        return Task.CompletedTask;
    }

    private void Apply(AIToolInstance instance, JsonNode data, HttpApiRequestToolSettings storedHttp, AlgoliaDocumentationToolSettings storedAlgolia)
    {
        if (data is not JsonObject json)
        {
            return;
        }

        if (IsHttp(instance) && instance.TryGet<HttpApiRequestToolSettings>(out var http))
        {
            ApplyHttp(instance, json, storedHttp ?? new HttpApiRequestToolSettings(), http);
        }
        else if (IsAlgolia(instance) && instance.TryGet<AlgoliaDocumentationToolSettings>(out var algolia))
        {
            var stored = storedAlgolia ?? new AlgoliaDocumentationToolSettings();
            var moved = ToolInstanceCredentialServers.HasAlgoliaMoved(stored.ApplicationId, algolia.ApplicationId);
            var isRemoved = false;

            algolia.ApiKey = GetSecretToSave(DocumentationToolConstants.AlgoliaDataProtectionPurpose, stored.ApiKey, algolia.ApiKey, moved, ref isRemoved);
            instance.Put(algolia);

            LogRemoved(instance, isRemoved);
        }
    }

    private void ApplyHttp(AIToolInstance instance, JsonObject json, HttpApiRequestToolSettings stored, HttpApiRequestToolSettings settings)
    {
        var moved = ToolInstanceCredentialServers.HasMoved(stored, settings.BaseUrl, settings.AuthenticationType, settings.TokenEndpoint);
        var isRemoved = false;

        settings.ApiKey = GetHttpSecretToSave(stored.ApiKey, settings.ApiKey, moved, ref isRemoved);
        settings.BearerToken = GetHttpSecretToSave(stored.BearerToken, settings.BearerToken, moved, ref isRemoved);
        settings.Password = GetHttpSecretToSave(stored.Password, settings.Password, moved, ref isRemoved);
        settings.ClientSecret = GetHttpSecretToSave(stored.ClientSecret, settings.ClientSecret, moved, ref isRemoved);

        ApplyHeaders(json, stored, settings, moved, ref isRemoved);

        instance.Put(settings);

        if (moved)
        {
            // Tokens another server issued are of no use to this one.
            instance.Properties.Remove(nameof(HttpApiRequestTokenState));
        }

        LogRemoved(instance, isRemoved);
    }

    // A default header, such as Authorization, often holds a token, so an export writes only its name.
    private static void ApplyHeaders(JsonObject json, HttpApiRequestToolSettings stored, HttpApiRequestToolSettings settings, bool moved, ref bool isRemoved)
    {
        if (stored.DefaultHeaders is not { Count: > 0 } || settings.DefaultHeaders is not { Count: > 0 })
        {
            return;
        }

        var given = GetMember(GetMember(GetMember(json, nameof(AIToolInstance.Properties)), nameof(HttpApiRequestToolSettings)), nameof(HttpApiRequestToolSettings.DefaultHeaders));

        foreach (var name in settings.DefaultHeaders.Keys.ToArray())
        {
            if (!stored.DefaultHeaders.TryGetValue(name, out var storedValue) ||
                string.IsNullOrWhiteSpace(storedValue) ||
                !string.IsNullOrWhiteSpace(GetMember(given, name)?.ToString()))
            {
                continue;
            }

            if (moved)
            {
                settings.DefaultHeaders.Remove(name);
                isRemoved = true;
            }
            else
            {
                settings.DefaultHeaders[name] = storedValue;
            }
        }
    }

    private string GetHttpSecretToSave(string stored, string value, bool moved, ref bool isRemoved)
        => GetSecretToSave(HttpApiRequestToolConstants.DataProtectionPurpose, stored, value, moved, ref isRemoved);

    // The value after the merge is what the update gives, or the stored one when the update leaves it out. The stored text
    // sent back is not the credential entered again: it is the protected credential itself.
    private string GetSecretToSave(string purpose, string stored, string value, bool moved, ref bool isRemoved)
    {
        if (ProtectedSettingExtensions.HasSecret(stored))
        {
            var isBlank = value is not null && string.IsNullOrWhiteSpace(value);

            if (isBlank || string.Equals(value, stored, StringComparison.Ordinal))
            {
                isRemoved |= moved;

                return moved ? null : stored;
            }
        }

        return ProtectedSettingExtensions.HasSecret(value)
            ? _dataProtectionProvider.ProtectSettingOnce(purpose, value)
            : value;
    }

    private void LogRemoved(AIToolInstance instance, bool isRemoved)
    {
        if (isRemoved)
        {
            _logger.LogWarning("The AI tool instance '{InstanceName}' moved to another server and its credentials were not given for it. The stored ones were removed, because they are not sent to a new server. Enter the credentials of the new server.", instance.Name.SanitizeLogValue());
        }
    }

    private static JsonNode GetMember(JsonNode node, string name)
        => node is JsonObject json
            ? json.FirstOrDefault(member => string.Equals(member.Key, name, StringComparison.OrdinalIgnoreCase)).Value
            : null;

    private static bool IsHttp(AIToolInstance instance)
        => string.Equals(instance.Source, HttpApiRequestToolConstants.SourceName, StringComparison.OrdinalIgnoreCase);

    private static bool IsAlgolia(AIToolInstance instance)
        => string.Equals(instance.Source, DocumentationToolConstants.AlgoliaSourceName, StringComparison.OrdinalIgnoreCase);
}
