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
/// instance was loaded. The admin editors, which update an instance without JSON, apply the same rule themselves; their
/// update arrives here as an empty object, and the credential they just protected must be left as it is.
/// </remarks>
public sealed class AIToolInstanceCredentialHandler : CatalogEntryHandlerBase<AIToolInstance>
{
    private readonly Dictionary<string, HttpApiRequestToolSettings> _httpSettings = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyDictionary<string, string>> _httpParameters = new(StringComparer.Ordinal);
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
            _httpParameters[instance.ItemId] = ToolInstanceCredentialServers.GetSecretParameters(instance);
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
        // A copy of a stored instance, made to check a change before it is saved, brings the stored credentials along.
        var id = GetMember(context.Data, nameof(AIToolInstance.ItemId)) is JsonValue value && value.TryGetValue<string>(out var text) ? text ?? string.Empty : string.Empty;

        Apply(context.Model, context.Data, _httpSettings.GetValueOrDefault(id), _httpParameters.GetValueOrDefault(id), _algoliaSettings.GetValueOrDefault(id));

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task UpdatingAsync(UpdatingContext<AIToolInstance> context, CancellationToken cancellationToken = default)
    {
        var id = context.Model.ItemId ?? string.Empty;

        Apply(context.Model, context.Data, _httpSettings.GetValueOrDefault(id), _httpParameters.GetValueOrDefault(id), _algoliaSettings.GetValueOrDefault(id));

        return Task.CompletedTask;
    }

    private void Apply(
        AIToolInstance instance,
        JsonNode data,
        HttpApiRequestToolSettings storedHttp,
        IReadOnlyDictionary<string, string> storedParameters,
        AlgoliaDocumentationToolSettings storedAlgolia)
    {
        if (data is not JsonObject { Count: > 0 } json)
        {
            return;
        }

        if (IsHttp(instance) && instance.TryGet<HttpApiRequestToolSettings>(out var http))
        {
            ApplyHttp(instance, json, storedHttp ?? new HttpApiRequestToolSettings(), storedParameters, http);
        }
        else if (IsAlgolia(instance) && instance.TryGet<AlgoliaDocumentationToolSettings>(out var algolia))
        {
            var stored = storedAlgolia ?? new AlgoliaDocumentationToolSettings();
            var moved = ToolInstanceCredentialServers.HasAlgoliaMoved(stored.ApplicationId, algolia.ApplicationId);
            var isRemoved = false;

            algolia.ApiKey = GetCredentialsInSecrets(json).Contains(nameof(algolia.ApiKey))
                ? null
                : GetSecretToSave(DocumentationToolConstants.AlgoliaDataProtectionPurpose, stored.ApiKey, algolia.ApiKey, moved, ref isRemoved);
            instance.Put(algolia);

            // A secret the tool names is a stored credential too.
            isRemoved |= instance.RemoveMovedSecretNames(json, _ => moved).Count > 0;

            LogRemoved(instance, isRemoved);
        }
    }

    private void ApplyHttp(
        AIToolInstance instance,
        JsonObject json,
        HttpApiRequestToolSettings stored,
        IReadOnlyDictionary<string, string> storedParameters,
        HttpApiRequestToolSettings settings)
    {
        var moved = ToolInstanceCredentialServers.HasMoved(stored, settings.BaseUrl, settings.AuthenticationType, settings.TokenEndpoint);
        var passwordMoved = ToolInstanceCredentialServers.HasPasswordMoved(stored, settings.BaseUrl, settings.AuthenticationType, settings.TokenEndpoint);
        var isRemoved = false;

        // A secret the update names takes the place of the stored value.
        var named = GetCredentialsInSecrets(json);

        settings.ApiKey = named.Contains(nameof(settings.ApiKey)) ? null : GetHttpSecretToSave(stored.ApiKey, settings.ApiKey, moved, ref isRemoved);
        settings.BearerToken = named.Contains(nameof(settings.BearerToken)) ? null : GetHttpSecretToSave(stored.BearerToken, settings.BearerToken, moved, ref isRemoved);
        settings.Password = named.Contains(nameof(settings.Password)) ? null : GetHttpSecretToSave(stored.Password, settings.Password, passwordMoved, ref isRemoved);
        settings.ClientSecret = named.Contains(nameof(settings.ClientSecret)) ? null : GetHttpSecretToSave(stored.ClientSecret, settings.ClientSecret, moved, ref isRemoved);

        ApplyHeaders(json, stored, settings, moved, ref isRemoved);

        instance.Put(settings);

        // A secret the tool names is a stored credential too.
        isRemoved |= instance.RemoveMovedSecretNames(
            json,
            credential => string.Equals(credential, nameof(settings.Password), StringComparison.OrdinalIgnoreCase) ? passwordMoved : moved).Count > 0;

        ApplyParameters(instance, storedParameters, ToolInstanceCredentialServers.HaveParametersMoved(stored, settings.BaseUrl), ref isRemoved);

        if (moved)
        {
            // Tokens another server issued are of no use to this one.
            instance.Properties.Remove(nameof(HttpApiRequestTokenState));
        }

        LogRemoved(instance, isRemoved);
    }

    // A secret parameter, such as a key in the query string, goes to the server as a credential does.
    private void ApplyParameters(AIToolInstance instance, IReadOnlyDictionary<string, string> stored, bool moved, ref bool isRemoved)
    {
        if (!instance.TryGet<AIToolInstanceParametersMetadata>(out var metadata) ||
            metadata.Parameters?.Any(parameter => parameter?.IsSecret == true) != true)
        {
            return;
        }

        foreach (var parameter in metadata.Parameters.Where(parameter => parameter is { IsSecret: true, Name: not null }))
        {
            parameter.DefaultValue = GetHttpSecretToSave(
                stored?.GetValueOrDefault(parameter.Name),
                parameter.DefaultValue?.ToString() ?? string.Empty,
                moved,
                ref isRemoved);

            if (!ProtectedSettingExtensions.HasSecret(parameter.DefaultValue as string))
            {
                // The binder leaves out a parameter without a value; an empty one would be sent.
                parameter.DefaultValue = null;
            }
        }

        instance.Put(metadata);
    }

    // A default header, such as Authorization, often holds a token, so an export writes only its name.
    private static void ApplyHeaders(JsonObject json, HttpApiRequestToolSettings stored, HttpApiRequestToolSettings settings, bool moved, ref bool isRemoved)
    {
        if (stored.DefaultHeaders is not { Count: > 0 } || settings.DefaultHeaders is not { Count: > 0 })
        {
            return;
        }

        var given = GetMember(GetMember(GetMember(json, nameof(AIToolInstance.Properties)), nameof(HttpApiRequestToolSettings)), nameof(HttpApiRequestToolSettings.DefaultHeaders));

        foreach (var (name, value) in settings.DefaultHeaders.ToArray())
        {
            // A value counts as given only when the tool got it: one under a name in another letter case may not be merged.
            if (!stored.DefaultHeaders.TryGetValue(name, out var storedValue) ||
                string.IsNullOrWhiteSpace(storedValue) ||
                (!string.IsNullOrWhiteSpace(value) && string.Equals(GetMember(given, name)?.ToString(), value, StringComparison.Ordinal)))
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

    private static HashSet<string> GetCredentialsInSecrets(JsonObject json)
        => SecretReferencesExtensions.GetCredentialsInSecrets(GetMember(json, nameof(AIToolInstance.Properties)) as JsonObject).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private string GetHttpSecretToSave(string stored, string value, bool moved, ref bool isRemoved)
        => GetSecretToSave(HttpApiRequestToolConstants.DataProtectionPurpose, stored, value, moved, ref isRemoved);

    // The value after the merge is what the update gives, or the stored one when the update leaves it out. Text this site
    // protected is never a credential entered again: whoever has it, such as from an old export, may not know the
    // credential, and could have it sent to a server of their own. Text it can't read may be a token of another application.
    private string GetSecretToSave(string purpose, string stored, string value, bool moved, ref bool isRemoved)
    {
        var isProtected = _dataProtectionProvider.CanUnprotectSetting(purpose, value);

        if (ProtectedSettingExtensions.HasSecret(stored))
        {
            var isBlank = value is not null && string.IsNullOrWhiteSpace(value);

            if (isBlank || isProtected || string.Equals(value, stored, StringComparison.Ordinal))
            {
                isRemoved |= moved;

                return moved ? null : stored;
            }
        }

        if (isProtected)
        {
            isRemoved = true;

            return null;
        }

        return ProtectedSettingExtensions.HasSecret(value)
            ? _dataProtectionProvider.ProtectSetting(purpose, value)
            : value;
    }

    private void LogRemoved(AIToolInstance instance, bool isRemoved)
    {
        if (isRemoved)
        {
            _logger.LogWarning("The AI tool instance '{InstanceName}' moved to another server, or signs in another way, and its credentials were not given for it in clear text. They were removed, because a stored credential is only sent where it was entered for. Enter the credentials again.", instance.Name.SanitizeLogValue());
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
