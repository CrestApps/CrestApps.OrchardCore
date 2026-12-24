using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Core.Recipes;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Recipes.Models;

namespace CrestApps.OrchardCore.AI.DataSources.Recipes;

/// <summary>
/// Imports AI data sources, matched by their item id. A data source without a source reads a search index profile.
/// </summary>
internal sealed class AIDataSourceStep : CatalogRecipeStepBase<AIDataSource>
{
    public const string StepKey = "AIDataSource";

    private readonly ISourceCatalogManager<AIDataSource> _dataManager;
    private readonly AIDataSourceSourceOptions _sourceOptions;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIDataSourceStep"/> class.
    /// </summary>
    /// <param name="dataManager">The data manager.</param>
    /// <param name="sourceOptions">The source options.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIDataSourceStep(
        ISourceCatalogManager<AIDataSource> dataManager,
        IOptions<AIDataSourceSourceOptions> sourceOptions,
        ILogger<AIDataSourceStep> logger,
        IStringLocalizer<AIDataSourceStep> stringLocalizer)
        : base(StepKey, "DataSources")
    {
        _dataManager = dataManager;
        _sourceOptions = sourceOptions.Value;
        _logger = logger;
        S = stringLocalizer;
    }

    protected override bool CanImport(JsonObject token, RecipeExecutionContext context)
    {
        var source = GetSource(token);

        if (_sourceOptions.Sources.Any(entry => string.Equals(entry.SourceType, source, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        context.Errors.Add(S["Invalid source used for AI data source '{0}'.", source]);

        return false;
    }

    protected override ValueTask<AIDataSource> FindByIdAsync(string id)
        => _dataManager.FindByIdAsync(id);

    protected override ValueTask UpdateAsync(AIDataSource entry, JsonObject token)
    {
        RemoveProtectedSecrets(token);

        // The manager replaces the stored settings with the recipe's, so the credentials to keep are added to the recipe's.
        if (token[nameof(AIDataSource.Properties)] is JsonObject brought)
        {
            // Two names that differ only in letter case are one to the store, so they are one to the checks below too.
            var properties = AISourceCatalogApi.Merge([], brought);
            token[nameof(AIDataSource.Properties)] = properties;

            var stored = JsonSerializer.SerializeToNode(entry.Properties, CatalogDeploymentSerializer.Options) as JsonObject;

            var given = properties.DeepClone().AsObject();

            IngestionSourceSecrets.KeepStored(properties, stored);
            SecretReferencesExtensions.KeepSecretNames(properties, stored);
            IngestionSourceCredentials.ReplaceSecretNames(properties, given);

            var removedSecrets = IngestionSourceCredentials.ClearMovedSecretNames(stored, properties, given)
                .Concat(IngestionSourceCredentials.ClearMovedSecrets(stored, properties))
                .ToArray();

            if (removedSecrets.Length > 0)
            {
                _logger.LogWarning("The AI data source '{DataSourceName}' moved to another server and these credentials were not given for it: {Credentials}. The stored ones were removed, because they are not sent to a new server. Enter the credentials of the new server.", entry.DisplayText.SanitizeLogValue(), string.Join(", ", removedSecrets).SanitizeLogValue());
            }
        }

        return _dataManager.UpdateAsync(entry, token);
    }

    protected override ValueTask<AIDataSource> NewAsync(JsonObject token, RecipeExecutionContext context)
    {
        RemoveProtectedSecrets(token);

        return _dataManager.NewAsync(GetSource(token), token);
    }

    protected override ValueTask<ValidationResultDetails> ValidateAsync(AIDataSource entry)
        => _dataManager.ValidateAsync(entry);

    protected override ValueTask CreateAsync(AIDataSource entry)
        => _dataManager.CreateAsync(entry);

    private void RemoveProtectedSecrets(JsonObject token)
    {
        var refused = IngestionSourceSecrets.RemoveProtected(token[nameof(AIDataSource.Properties)]);

        if (refused.Count > 0)
        {
            _logger.LogWarning("These credentials of the AI data source '{DataSourceName}' are encrypted in the recipe, so they were left out: {Credentials}. Stored ones are kept while the server stays the same. Enter any other again.", token[nameof(AIDataSource.DisplayText)]?.ToString().SanitizeLogValue(), string.Join(", ", refused).SanitizeLogValue());
        }
    }

    private static string GetSource(JsonObject token)
    {
        var source = token[nameof(AIDataSource.Source)]?.GetValue<string>();

        return string.IsNullOrWhiteSpace(source)
            ? AIDataSourceSourceTypes.SearchIndexProfile
            : source;
    }
}
