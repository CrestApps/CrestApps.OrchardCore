using System.Text.Json.Nodes;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Recipes;
using CrestApps.OrchardCore.AI.Providers.CustomLlm;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Recipes.Models;
using static CrestApps.OrchardCore.AI.Providers.CustomLlm.CustomLlmConnection;

namespace CrestApps.OrchardCore.AI.Recipes;

/// <summary>
/// Imports AI provider connections. A connection is matched by its item id, then by its name and source.
/// </summary>
internal sealed class AIProviderConnectionsStep : CatalogRecipeStepBase<AIProviderConnection>
{
    /// <summary>
    /// The recipe step key used to identify this handler.
    /// </summary>
    public const string StepKey = "AIProviderConnections";

    private readonly INamedSourceCatalogManager<AIProviderConnection> _manager;
    private readonly IEnumerable<ICatalogEntryHandler<AIProviderConnection>> _handlers;
    private readonly AIOptions _aiOptions;
    private readonly ILogger _logger;
    private readonly IAIEndpointPolicy _endpointPolicy;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProviderConnectionsStep"/> class.
    /// </summary>
    /// <param name="manager">The AI provider connection manager.</param>
    /// <param name="handlers">The handlers an update is applied through before it is validated.</param>
    /// <param name="aiOptions">The AI configuration options.</param>
    /// <param name="logger">The logger, to warn about encrypted credentials that are left out.</param>
    /// <param name="stringLocalizer">The string localizer for error messages.</param>
    public AIProviderConnectionsStep(
        INamedSourceCatalogManager<AIProviderConnection> manager,
        IEnumerable<ICatalogEntryHandler<AIProviderConnection>> handlers,
        IOptions<AIOptions> aiOptions,
        ILogger<AIProviderConnectionsStep> logger,
        IAIEndpointPolicy endpointPolicy,
        IStringLocalizer<AIProfileStep> stringLocalizer)
        : base(StepKey, "Connections")
    {
        _manager = manager;
        _handlers = handlers;
        _aiOptions = aiOptions.Value;
        _logger = logger;
        _endpointPolicy = endpointPolicy;
        S = stringLocalizer;
    }

    protected override bool CanImport(JsonObject token, RecipeExecutionContext context)
    {
        if (DetachedCatalogUpdate.CanFind<AIProviderConnection>(token, _logger, nameof(AIProviderConnection.Name), nameof(AIProviderConnection.Source), nameof(AIProviderConnection.ClientName)))
        {
            UseProviderName(token, nameof(AIProviderConnection.Source));
            UseProviderName(token, nameof(AIProviderConnection.ClientName));

            return true;
        }

        context.Errors.Add(GetUnreadableError());

        return false;
    }

    protected override ValueTask<AIProviderConnection> FindByIdAsync(string id)
        => _manager.FindByIdAsync(id);

    protected override async ValueTask<CatalogRecipeLookup<AIProviderConnection>> FindExistingAsync(JsonObject token, RecipeExecutionContext context)
    {
        var source = GetSource(token);

        if (string.IsNullOrEmpty(source))
        {
            context.Errors.Add(S["Could not find connection-source value. The profile will not be imported."]);

            return CatalogRecipeLookup<AIProviderConnection>.Skip;
        }

        var name = token[nameof(AIProviderConnection.Name)]?.GetValue<string>()?.Trim();

        return CatalogRecipeLookup<AIProviderConnection>.Found(string.IsNullOrEmpty(name) ? null : await _manager.GetAsync(name, source));
    }

    // The update is validated on a copy, so a rejected one leaves the stored entry as it was.
    protected override async ValueTask<AIProviderConnection> PrepareUpdateAsync(AIProviderConnection entry, JsonObject token)
    {
        if (IsConfigured(entry))
        {
            return entry;
        }

        // An endpoint on the site's own network is refused from what the recipe sends, as the tool instance step does (C13).
        if (AIRecipeEndpoints.FindRefusedInRecipe(token, _endpointPolicy, webSocketName: GetWebSocketName(GetUpdatedSource(entry, token))) is { } refused)
        {
            throw new InvalidOperationException($"The recipe can't point the AI provider connection '{entry.ItemId}' at '{refused}': it is on the site's own network. Use a public address, or ask the host to allow a private network for AI connections.");
        }

        RemoveProtectedSecrets(token);

        var updated = await DetachedCatalogUpdate.ApplyAsync(entry, token, _handlers, _logger);

        if (updated is not null)
        {
            KeepKeyWithItsServer(entry, updated, token);
        }

        return updated;
    }

    protected override ValueTask CommitUpdateAsync(AIProviderConnection entry, JsonObject token)
    {
        if (IsConfigured(entry))
        {
            _logger.LogWarning("The AI provider connection '{ConnectionName}' is defined in the site's configuration, so the recipe left it as it is. Change it in the configuration.", entry.Name.SanitizeLogValue());

            return ValueTask.CompletedTask;
        }

        return _manager.UpdateAsync(entry, token);
    }

    protected override async ValueTask<AIProviderConnection> NewAsync(JsonObject token, RecipeExecutionContext context)
    {
        var source = GetSource(token);

        if (!_aiOptions.ConnectionSources.TryGetValue(source, out _))
        {
            context.Errors.Add(S["Unable to find a connection-source that can handle the source '{0}'.", source]);

            return null;
        }

        RemoveProtectedSecrets(token);

        if (!await DetachedCatalogUpdate.CanReadAsync(new AIProviderConnection { Source = source }, token, _handlers, _logger))
        {
            context.Errors.Add(GetUnreadableError());

            return null;
        }

        return await _manager.NewAsync(source, token);
    }

    protected override async ValueTask<ValidationResultDetails> ValidateAsync(AIProviderConnection entry)
    {
        // PrepareUpdateAsync found a value that can't be read.
        if (entry is null)
        {
            var unreadable = new ValidationResultDetails();
            unreadable.Fail(new System.ComponentModel.DataAnnotations.ValidationResult(GetUnreadableError()));

            return unreadable;
        }

        if (IsConfigured(entry))
        {
            return new ValidationResultDetails();
        }

        var result = await _manager.ValidateAsync(entry);

        // The editor refuses an endpoint on the site's own network; a recipe is held to the same rule.
        if (AIRecipeEndpoints.FindRefused(entry, _endpointPolicy, webSocketName: GetWebSocketName(entry.Source)) is { } refused)
        {
            result.Fail(new System.ComponentModel.DataAnnotations.ValidationResult(S["The endpoint '{0}' is on the site's own network. Use a public address, or ask the host to allow a private network for AI connections.", refused]));
        }

        return result;
    }

    protected override ValueTask CreateAsync(AIProviderConnection entry)
        => _manager.CreateAsync(entry);

    // Whoever has the encrypted text of a key, such as from an old export, may not know the key.
    private void RemoveProtectedSecrets(JsonObject token)
    {
        var refused = IngestionSourceSecrets.RemoveProtected(token);

        if (refused.Count > 0)
        {
            _logger.LogWarning("These credentials of the AI provider connection '{ConnectionName}' are encrypted in the recipe, so they were left out: {Credentials}. Stored ones are kept while the server stays the same. Enter any other again.", token[nameof(AIProviderConnection.Name)]?.ToString().SanitizeLogValue(), string.Join(", ", refused).SanitizeLogValue());
        }
    }

    private string GetUnreadableError()
        => S["An AI provider connection was not imported, because one of its values can't be read, such as a number in the place of text. The log names the connection."];

    // A connection of the site's configuration is changed there only. One that was saved, which has a date it was modified,
    // is updated like any other, whatever its flag says.
    internal static bool IsConfigured(AIProviderConnection entry)
        => entry.IsReadOnly && entry.ModifiedUtc is null;

    // The API key of a custom LLM connection stays with the server it was given for: a connection that moves to another
    // server, or to or from another provider, has the key the recipe gives, or none. The settings handlers of the other
    // providers do the same for the key in their own metadata.
    private void KeepKeyWithItsServer(AIProviderConnection entry, AIProviderConnection updated, JsonObject token)
    {
        var wasCustomLlm = IsCustomLlm(entry.Source);
        var isCustomLlm = IsCustomLlm(updated.Source);

        if ((!wasCustomLlm && !isCustomLlm) || string.IsNullOrWhiteSpace(GetSetting(entry, ApiKeyName)))
        {
            return;
        }

        if (wasCustomLlm &&
            isCustomLlm &&
            !CredentialDestination.IsAnotherServer(ToWebSocketAddress(GetSetting(entry, EndpointName)), ToWebSocketAddress(GetSetting(updated, EndpointName))))
        {
            return;
        }

        var properties = token[nameof(AIProviderConnection.Properties)] as JsonObject;
        var names = properties?.Select(property => property.Key).Where(name => string.Equals(name, ApiKeyName, StringComparison.OrdinalIgnoreCase)).ToArray() ?? [];

        // The recipe gives the key of the new server.
        if (names.Length > 0 && properties[names[names.Length - 1]] is JsonValue)
        {
            return;
        }

        if (properties is null)
        {
            token[nameof(AIProviderConnection.Properties)] = properties = [];
        }

        foreach (var name in names)
        {
            properties.Remove(name);
        }

        // The update merges the properties into the stored ones, so a blank key replaces the stored one.
        properties[ApiKeyName] = string.Empty;

        _logger.LogWarning("The AI provider connection '{ConnectionName}' moves to another server or provider and the recipe gives no API key for it. The stored key stays with the old one, so the update has no key.", entry.Name.SanitizeLogValue());
    }

    // The custom LLM provider uses an https:// address as wss://, so both name the same server.
    private static string ToWebSocketAddress(string address)
        => Uri.TryCreate(address?.Trim(), UriKind.Absolute, out var uri)
            ? CustomLlmClientProvider.ToWebSocketUri(uri).ToString()
            : address;

    // Only a custom LLM server is called over a WebSocket, at the address its client provider reads from this property.
    private static string GetWebSocketName(string source)
        => IsCustomLlm(source) ? EndpointName : null;

    // The source the update leaves the connection with, read as the connection's handler reads it.
    private static string GetUpdatedSource(AIProviderConnection entry, JsonObject token)
    {
        var source = GetSource(token)?.Trim() ?? token[nameof(AIProviderConnection.ClientName)]?.GetValue<string>()?.Trim();

        return string.IsNullOrEmpty(source) ? entry.Source : source;
    }

    // A recipe may write a provider's name in any letter case. Its handlers know the name as the provider writes it.
    private void UseProviderName(JsonObject token, string name)
    {
        var written = token[name]?.GetValue<string>()?.Trim();

        if (_aiOptions.ConnectionSources.Keys.FirstOrDefault(provider => string.Equals(provider, written, StringComparison.OrdinalIgnoreCase)) is { } known)
        {
            token[name] = known;
        }
    }

    private static string GetSource(JsonObject token)
        => token[nameof(AIProviderConnection.Source)]?.GetValue<string>();
}
