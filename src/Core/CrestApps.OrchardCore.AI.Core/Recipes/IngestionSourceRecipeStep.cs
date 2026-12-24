using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Core.Recipes;
using Microsoft.Extensions.Logging;
using OrchardCore.Recipes.Models;

namespace CrestApps.OrchardCore.AI.Core.Recipes;

/// <summary>
/// Imports ingestion sources, such as file sources and web crawlers, that a recipe step carries in one array. A source is
/// matched by its <c>ItemId</c>, then by its display text within the same source kind, so a second run updates it.
/// </summary>
/// <remarks>
/// A source's kind must be one that is registered on the site, which the derived step checks in
/// <see cref="IsKnownSource"/>. Secrets are never carried by an export: when an update leaves one out, the stored secret
/// is kept, unless the update moves the source to another server: the secret is then removed and a warning is logged. A
/// new source without one waits for an administrator to enter it.
/// </remarks>
/// <typeparam name="TSource">The ingestion source type.</typeparam>
public abstract class IngestionSourceRecipeStep<TSource> : CatalogRecipeStepBase<TSource>
    where TSource : IngestionSource
{
    private readonly ISourceCatalogManager<TSource> _manager;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="IngestionSourceRecipeStep{TSource}"/> class.
    /// </summary>
    /// <param name="stepName">The name of the recipe step.</param>
    /// <param name="entriesName">The name of the step member that holds the array of sources.</param>
    /// <param name="manager">The manager the sources are created and updated through.</param>
    /// <param name="logger">The logger.</param>
    protected IngestionSourceRecipeStep(
        string stepName,
        string entriesName,
        ISourceCatalogManager<TSource> manager,
        ILogger logger)
        : base(stepName, entriesName)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(logger);

        _manager = manager;
        _logger = logger;
    }

    /// <summary>
    /// Says whether a source kind is registered on this site.
    /// </summary>
    /// <param name="source">The source kind the recipe names.</param>
    /// <returns><see langword="true"/> when the kind is registered.</returns>
    protected abstract bool IsKnownSource(string source);

    /// <summary>
    /// Gets the error reported for a source that names no kind, or a kind that is not registered.
    /// </summary>
    /// <param name="displayText">The display text of the source.</param>
    /// <param name="source">The source kind the recipe names, if any.</param>
    /// <returns>The error message.</returns>
    protected abstract string UnknownSourceError(string displayText, string source);

    /// <inheritdoc/>
    protected override ValueTask<TSource> FindByIdAsync(string id)
        => _manager.FindByIdAsync(id);

    /// <inheritdoc/>
    protected override async ValueTask<CatalogRecipeLookup<TSource>> FindExistingAsync(JsonObject token, RecipeExecutionContext context)
    {
        var source = Text(token, nameof(IngestionSource.Source));
        var displayText = Text(token, nameof(IngestionSource.DisplayText))?.Trim();

        if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(displayText))
        {
            return CatalogRecipeLookup<TSource>.NotFound;
        }

        var entry = (await _manager.GetAsync(source))
            .FirstOrDefault(item => string.Equals(item.DisplayText?.Trim(), displayText, StringComparison.OrdinalIgnoreCase));

        return entry is null ? CatalogRecipeLookup<TSource>.NotFound : CatalogRecipeLookup<TSource>.Found(entry);
    }

    /// <inheritdoc/>
    protected override async ValueTask<TSource> NewAsync(JsonObject token, RecipeExecutionContext context)
    {
        var source = Text(token, nameof(IngestionSource.Source));

        if (string.IsNullOrEmpty(source) || !IsKnownSource(source))
        {
            context.Errors.Add(UnknownSourceError(Text(token, nameof(IngestionSource.DisplayText)), source));

            return null;
        }

        RemoveProtectedSecrets(token);

        return await _manager.NewAsync(source, token);
    }

    /// <inheritdoc/>
    protected override async ValueTask UpdateAsync(TSource entry, JsonObject token)
    {
        RemoveProtectedSecrets(token);
        KeepStoredSecrets(entry, token);

        await _manager.UpdateAsync(entry, token);
    }

    /// <inheritdoc/>
    protected override ValueTask<ValidationResultDetails> ValidateAsync(TSource entry)
        => _manager.ValidateAsync(entry);

    /// <inheritdoc/>
    protected override ValueTask CreateAsync(TSource entry)
        => _manager.CreateAsync(entry);

    private void RemoveProtectedSecrets(JsonObject token)
    {
        var refused = Find(token, nameof(IngestionSource.Properties)).SelectMany(IngestionSourceSecrets.RemoveProtected).ToArray();

        if (refused.Length > 0)
        {
            _logger.LogWarning("These credentials of the source '{SourceName}' are encrypted in the recipe, so they were left out: {Credentials}. Stored ones are kept while the server stays the same. Enter any other again.", Text(token, nameof(IngestionSource.DisplayText)).SanitizeLogValue(), string.Join(", ", refused).SanitizeLogValue());
        }
    }

    private void KeepStoredSecrets(TSource entry, JsonObject token)
    {
        var changesSource = Find(token, nameof(IngestionSource.Source)).Any(source => source is not null && !string.Equals(source.ToString().Trim(), entry.Source, StringComparison.OrdinalIgnoreCase));
        var given = Find(token, nameof(IngestionSource.Properties)).OfType<JsonObject>().ToArray();

        if (given.Length == 0 && !changesSource)
        {
            return;
        }

        // The save finds names ignoring case, so whichever of two that differ in case it applies, the check sees both.
        var properties = given.Aggregate(new JsonObject(), AISourceCatalogApi.Merge);

        var stored = JsonSerializer.SerializeToNode(entry.Properties, CatalogDeploymentSerializer.Options) as JsonObject ?? [];

        // What the update leaves out stays as it is, so whether the source moves is read from the merged settings.
        var changed = AISourceCatalogApi.Merge(stored.DeepClone().AsObject(), properties);

        IngestionSourceSecrets.KeepStored(changed, stored);

        IngestionSourceCredentials.ReplaceSecretNames(changed, properties);

        // The names of secrets first: clearing one doesn't change what moves.
        var removed = (changesSource
                ? IngestionSourceCredentials.ClearSecretNames(changed, properties)
                : IngestionSourceCredentials.ClearMovedSecretNames(stored, changed, properties))
            .Concat(IngestionSourceCredentials.ClearMovedSecrets(stored, changed))
            .ToArray();

        foreach (var name in token.Select(member => member.Key).Where(name => string.Equals(name, nameof(IngestionSource.Properties), StringComparison.OrdinalIgnoreCase)).ToArray())
        {
            token.Remove(name);
        }

        token[nameof(IngestionSource.Properties)] = changed;

        if (removed.Length > 0)
        {
            _logger.LogWarning(
                "A recipe moved the source '{SourceName}' ({SourceId}) to another server without giving its credential again. The stored {Secrets} was removed, because it is not sent to a new server. Enter the credential of the new server.",
                entry.DisplayText.SanitizeLogValue(),
                entry.ItemId.SanitizeLogValue(),
                string.Join(", ", removed).SanitizeLogValue());
        }
    }

    private static JsonNode[] Find(JsonObject token, string name)
        => token.Where(member => string.Equals(member.Key, name, StringComparison.OrdinalIgnoreCase)).Select(member => member.Value).ToArray();

    private static string Text(JsonObject token, string name)
        => token[name] is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text) ? text : null;
}
