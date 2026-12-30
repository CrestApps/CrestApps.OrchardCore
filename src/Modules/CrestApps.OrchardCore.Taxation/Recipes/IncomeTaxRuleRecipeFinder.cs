using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using OrchardCore.Recipes.Models;
using OrchardCore.Recipes.Services;

namespace CrestApps.OrchardCore.Taxation.Recipes;

/// <summary>
/// Reads the income tax rules the shipped recipes have, from the recipes themselves, so a new recipe is found without
/// being listed anywhere. What they have is kept in memory for a while: the files only change with a new version.
/// </summary>
internal sealed class IncomeTaxRuleRecipeFinder : IIncomeTaxRuleRecipeFinder
{
    // Every recipe that adds tax rules says so; the others aren't read.
    private const string Category = "taxation";
    private const string CacheKey = "CrestApps.OrchardCore.Taxation.IncomeTaxRuleRecipes";

    private readonly IEnumerable<IRecipeHarvester> _harvesters;
    private readonly IMemoryCache _memoryCache;
    private readonly ILogger _logger;

    public IncomeTaxRuleRecipeFinder(IEnumerable<IRecipeHarvester> harvesters, IMemoryCache memoryCache, ILogger<IncomeTaxRuleRecipeFinder> logger)
    {
        _harvesters = harvesters;
        _memoryCache = memoryCache;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<string> FindAsync(string taxCode, DateOnly day, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(taxCode))
        {
            return null;
        }

        var shipped = await _memoryCache.GetOrCreateAsync(CacheKey, entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1);

            return ReadAsync(cancellationToken);
        });

        return shipped
            .Where(rule => string.Equals(rule.TaxCode, taxCode, StringComparison.OrdinalIgnoreCase) && rule.From <= day && (rule.To is null || rule.To >= day))
            .OrderByDescending(rule => rule.From)
            .FirstOrDefault()?.Recipe;
    }

    private async Task<List<ShippedRule>> ReadAsync(CancellationToken cancellationToken)
    {
        var rules = new List<ShippedRule>();

        foreach (var harvester in _harvesters)
        {
            foreach (var recipe in await harvester.HarvestRecipesAsync())
            {
                if (!recipe.IsSetupRecipe && recipe.Categories?.Contains(Category, StringComparer.OrdinalIgnoreCase) == true)
                {
                    rules.AddRange(await ReadAsync(recipe, cancellationToken));
                }
            }
        }

        return rules;
    }

    private async Task<List<ShippedRule>> ReadAsync(RecipeDescriptor recipe, CancellationToken cancellationToken)
    {
        var name = string.IsNullOrEmpty(recipe.DisplayName) ? recipe.Name : recipe.DisplayName;
        var found = new List<ShippedRule>();

        try
        {
            await using var stream = recipe.RecipeFileInfo.CreateReadStream();
            var document = await JsonNode.ParseAsync(stream, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }, cancellationToken: cancellationToken);

            foreach (var step in document?["steps"]?.AsArray() ?? [])
            {
                if (step?["name"]?.GetValue<string>() != TaxationConstants.IncomeTaxRulesRecipeStepName)
                {
                    continue;
                }

                foreach (var rule in step["Rules"]?.AsArray() ?? [])
                {
                    if (rule?["TaxCode"]?.GetValue<string>() is { Length: > 0 } code && DateOnly.TryParse(rule["EffectiveFrom"]?.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture, out var from))
                    {
                        found.Add(new ShippedRule(code, from, DateOnly.TryParse(rule["EffectiveTo"]?.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture, out var to) ? to : null, name));
                    }
                }
            }
        }
        catch (Exception exception) when (exception is JsonException or IOException or InvalidOperationException)
        {
            _logger.LogWarning(exception, "The recipe '{RecipeName}' could not be read to find the income tax rules it has.", recipe.Name);
        }

        return found;
    }

    private sealed record ShippedRule(string TaxCode, DateOnly From, DateOnly? To, string Recipe);
}
