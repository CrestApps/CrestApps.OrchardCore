using System.Text.Json.Nodes;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Recipes;
using CrestApps.OrchardCore.Core.Recipes;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Recipes.Models;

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
    protected override ValueTask<AIProviderConnection> PrepareUpdateAsync(AIProviderConnection entry, JsonObject token)
    {
        // An endpoint on the site's own network is refused from what the recipe sends, as the tool instance step does (C13).
        if (AIRecipeEndpoints.FindRefusedInRecipe(token, _endpointPolicy) is { } refused)
        {
            throw new InvalidOperationException($"The recipe can't point the AI provider connection '{entry.ItemId}' at '{refused}': it is on the site's own network. Use a public address, or ask the host to allow a private network for AI connections.");
        }

        RemoveProtectedSecrets(token);

        return DetachedCatalogUpdate.ApplyAsync(entry, token, _handlers, _logger);
    }

    protected override ValueTask CommitUpdateAsync(AIProviderConnection entry, JsonObject token)
        => _manager.UpdateAsync(entry, token);

    protected override async ValueTask<AIProviderConnection> NewAsync(JsonObject token, RecipeExecutionContext context)
    {
        var source = GetSource(token);

        if (!_aiOptions.ConnectionSources.TryGetValue(source, out _))
        {
            context.Errors.Add(S["Unable to find a connection-source that can handle the source '{0}'.", source]);

            return null;
        }

        RemoveProtectedSecrets(token);

        return await _manager.NewAsync(source, token);
    }

    protected override async ValueTask<ValidationResultDetails> ValidateAsync(AIProviderConnection entry)
    {
        var result = await _manager.ValidateAsync(entry);

        // The editor refuses an endpoint on the site's own network; a recipe is held to the same rule.
        if (AIRecipeEndpoints.FindRefused(entry, _endpointPolicy) is { } refused)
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

    private static string GetSource(JsonObject token)
        => token[nameof(AIProviderConnection.Source)]?.GetValue<string>();
}
