using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.Core.Recipes;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Recipes.Models;

namespace CrestApps.OrchardCore.AI.Recipes;

/// <summary>
/// Imports AI tool instances. An instance is matched by its item id, then by its name.
/// </summary>
internal sealed class AIToolInstanceStep : CatalogRecipeStepBase<AIToolInstance>
{
    /// <summary>
    /// The recipe step key used to identify this handler.
    /// </summary>
    public const string StepKey = "AIToolInstances";

    private readonly ISourceCatalogManager<AIToolInstance> _manager;
    private readonly INamedCatalog<AIToolInstance> _instancesCatalog;
    private readonly AIOptions _aiOptions;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolInstanceStep"/> class.
    /// </summary>
    /// <param name="manager">The AI tool instance catalog manager.</param>
    /// <param name="instancesCatalog">The named catalog used to resolve instances by name.</param>
    /// <param name="aiOptions">The AI configuration options.</param>
    /// <param name="stringLocalizer">The string localizer for error messages.</param>
    public AIToolInstanceStep(
        ISourceCatalogManager<AIToolInstance> manager,
        INamedCatalog<AIToolInstance> instancesCatalog,
        IOptions<AIOptions> aiOptions,
        IStringLocalizer<AIToolInstanceStep> stringLocalizer)
        : base(StepKey, "Instances")
    {
        _manager = manager;
        _instancesCatalog = instancesCatalog;
        _aiOptions = aiOptions.Value;
        S = stringLocalizer;
    }

    protected override ValueTask<AIToolInstance> FindByIdAsync(string id)
        => _manager.FindByIdAsync(id);

    protected override async ValueTask<CatalogRecipeLookup<AIToolInstance>> FindExistingAsync(JsonObject token, RecipeExecutionContext context)
    {
        var name = token[nameof(AIToolInstance.Name)]?.GetValue<string>()?.Trim();

        var found = string.IsNullOrEmpty(name) ? null : await _instancesCatalog.FindByNameAsync(name);

        // Loaded again through the manager: its handlers have to see what is stored before the recipe is merged, or they
        // can't tell that a credential would move to another server or that who may call the tool changes.
        return CatalogRecipeLookup<AIToolInstance>.Found(found is null ? null : await _manager.FindByIdAsync(found.ItemId));
    }

    protected override ValueTask UpdateAsync(AIToolInstance entry, JsonObject token)
        => _manager.UpdateAsync(entry, token);

    protected override async ValueTask<AIToolInstance> NewAsync(JsonObject token, RecipeExecutionContext context)
    {
        var source = token[nameof(AIToolInstance.Source)]?.GetValue<string>();

        if (string.IsNullOrEmpty(source))
        {
            context.Errors.Add(S["Could not find tool instance source value. The tool instance will not be imported."]);

            return null;
        }

        if (!_aiOptions.ToolInstanceSources.TryGetValue(source, out _))
        {
            context.Errors.Add(S["Unable to find a tool instance source that can handle the source '{0}'.", source]);

            return null;
        }

        return await _manager.NewAsync(source, token);
    }

    protected override ValueTask<ValidationResultDetails> ValidateAsync(AIToolInstance entry)
    {
        // An export leaves out the values of secret parameters, and a tool that moves loses them. As the other credentials,
        // they are entered on the instance's page after the import, so a missing one doesn't stop the recipe.
        var candidate = AISourceCatalogApi.AsStored(entry);

        candidate?.Alter<AIToolInstanceParametersMetadata>(metadata =>
        {
            foreach (var parameter in metadata.Parameters?.Where(parameter => parameter is { IsSecret: true, DefaultValue: null }) ?? [])
            {
                parameter.DefaultValue = "-";
            }
        });

        return _manager.ValidateAsync(candidate);
    }

    protected override ValueTask CreateAsync(AIToolInstance entry)
        => _manager.CreateAsync(entry);
}
