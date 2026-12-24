using System.Text.Json.Nodes;
using CrestApps.Core.AI.A2A.Models;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Recipes;
using CrestApps.OrchardCore.Core.Recipes;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Recipes.Models;

namespace CrestApps.OrchardCore.AI.A2A.Recipes;

/// <summary>
/// Imports A2A connections, matched by their item id.
/// </summary>
internal sealed class A2AConnectionStep : CatalogRecipeStepBase<A2AConnection>
{
    public const string StepKey = "A2AConnection";

    /// <summary>
    /// The member of the step that holds the connections.
    /// </summary>
    public const string EntriesName = "Connections";

    private readonly ICatalogManager<A2AConnection> _manager;
    private readonly ILogger _logger;
    private readonly IAIEndpointPolicy _endpointPolicy;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="A2AConnectionStep"/> class.
    /// </summary>
    /// <param name="manager">The connection manager.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    /// <param name="endpointPolicy">The policy the editor holds the agent's endpoint and token endpoint to.</param>
    public A2AConnectionStep(
        ICatalogManager<A2AConnection> manager,
        ILogger<A2AConnectionStep> logger,
        IStringLocalizer<A2AConnectionStep> stringLocalizer,
        IAIEndpointPolicy endpointPolicy)
        : base(StepKey, EntriesName)
    {
        _manager = manager;
        _logger = logger;
        _endpointPolicy = endpointPolicy;
        S = stringLocalizer;
    }

    protected override ValueTask<A2AConnection> FindByIdAsync(string id)
        => _manager.FindByIdAsync(id);

    protected override ValueTask UpdateAsync(A2AConnection entry, JsonObject token)
    {
        RemoveEncryptedCredentials(token);

        return _manager.UpdateAsync(entry, token);
    }

    protected override ValueTask<A2AConnection> PrepareUpdateAsync(A2AConnection entry, JsonObject token)
    {
        // The catalog saves an update as it applies it, before the step validates the result, so an endpoint on the site's
        // own network is refused here, from what the recipe sends, before anything is saved (C13).
        if (AIRecipeEndpoints.FindRefusedInRecipe(token, _endpointPolicy) is { } refused)
        {
            throw new InvalidOperationException($"The recipe can't point the A2A connection '{entry.ItemId}' at '{refused}': it is on the site's own network. Use a public address, or ask the host to allow a private network for AI connections.");
        }

        return base.PrepareUpdateAsync(entry, token);
    }

    protected override ValueTask<A2AConnection> NewAsync(JsonObject token, RecipeExecutionContext context)
    {
        RemoveEncryptedCredentials(token);

        return _manager.NewAsync(token);
    }

    protected override async ValueTask<ValidationResultDetails> ValidateAsync(A2AConnection entry)
    {
        var result = await _manager.ValidateAsync(entry);

        // The editor refuses an endpoint or OAuth2 token endpoint on the site's own network; a recipe is held to the
        // same rule (review 11, C13).
        if (AIRecipeEndpoints.FindRefused(entry, _endpointPolicy) is { } refused)
        {
            result.Fail(new System.ComponentModel.DataAnnotations.ValidationResult(S["The endpoint '{0}' is on the site's own network. Use a public address, or ask the host to allow a private network for AI connections.", refused]));
        }

        return result;
    }

    protected override ValueTask CreateAsync(A2AConnection entry)
        => _manager.CreateAsync(entry);

    // Whoever has encrypted text, such as from an old export, may not know the credential, and could have it sent to a
    // server of their own.
    private void RemoveEncryptedCredentials(JsonObject token)
    {
        var refused = IngestionSourceSecrets.RemoveProtected(token[nameof(A2AConnection.Properties)]);

        if (refused.Count > 0)
        {
            _logger.LogWarning(
                "These credentials of the A2A connection '{ConnectionName}' are encrypted in the recipe, so they were left out: {Credentials}. Stored ones are kept while the server stays the same. Enter any other again.",
                token[nameof(A2AConnection.DisplayText)]?.ToString().SanitizeLogValue(),
                string.Join(", ", refused).SanitizeLogValue());
        }
    }
}
