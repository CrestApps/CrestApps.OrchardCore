using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Extensions;

namespace CrestApps.OrchardCore.Core.Recipes;

/// <summary>
/// Adds the records of a module's recipe (its Recipes folder) that a site doesn't have yet, without running the recipe's
/// other steps and without the Recipes feature. A migration uses it, so turning a feature on, or updating a site that had it
/// on, gives the records, and the recipe stays the only copy of them: it is also on the Recipes page to put them back. A
/// record the site has is left as it is.
/// </summary>
public sealed class CatalogRecipeSeeder
{
    private readonly IHostEnvironment _hostEnvironment;
    private readonly IExtensionManager _extensionManager;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="CatalogRecipeSeeder"/> class.
    /// </summary>
    /// <param name="hostEnvironment">The host environment.</param>
    /// <param name="extensionManager">The extension manager.</param>
    /// <param name="logger">The logger.</param>
    public CatalogRecipeSeeder(IHostEnvironment hostEnvironment, IExtensionManager extensionManager, ILogger<CatalogRecipeSeeder> logger)
    {
        _hostEnvironment = hostEnvironment;
        _extensionManager = extensionManager;
        _logger = logger;
    }

    /// <summary>
    /// Gets the records of the steps of one name in a recipe.
    /// </summary>
    /// <param name="recipe">The recipe.</param>
    /// <param name="stepName">The name of the steps.</param>
    /// <param name="entriesName">The member of a step that holds the records.</param>
    /// <returns>The records.</returns>
    public static IEnumerable<JsonObject> Entries(JsonNode recipe, string stepName, string entriesName)
        => (recipe?["steps"] as JsonArray ?? [])
            .OfType<JsonObject>()
            .Where(step => string.Equals(step["name"]?.GetValue<string>(), stepName, StringComparison.OrdinalIgnoreCase))
            .SelectMany(step => (step[entriesName] as JsonArray ?? []).OfType<JsonObject>());

    /// <summary>
    /// Reads the records of a module's recipe.
    /// </summary>
    /// <param name="moduleId">The module whose Recipes folder has the recipe.</param>
    /// <param name="recipeFileName">The recipe's file name.</param>
    /// <param name="stepName">The name of the recipe step.</param>
    /// <param name="entriesName">The member of the step that holds the records.</param>
    /// <returns>The records; none when the module has no such recipe.</returns>
    public async Task<IReadOnlyList<JsonObject>> ReadAsync(string moduleId, string recipeFileName, string stepName, string entriesName)
    {
        ArgumentException.ThrowIfNullOrEmpty(moduleId);
        ArgumentException.ThrowIfNullOrEmpty(recipeFileName);

        // The module's files, embedded in it, are under its sub path of the content root.
        var extension = _extensionManager.GetExtension(moduleId);
        var file = extension?.Exists == true
            ? _hostEnvironment.ContentRootFileProvider.GetFileInfo(Path.Combine(extension.SubPath, "Recipes", recipeFileName))
            : null;

        JsonNode recipe = null;

        if (file?.Exists == true)
        {
            await using var stream = file.CreateReadStream();

            recipe = await JsonNode.ParseAsync(stream);
        }

        return [.. Entries(recipe, stepName, entriesName)];
    }

    /// <summary>
    /// Adds the records of a module's recipe that the site doesn't have yet.
    /// </summary>
    /// <typeparam name="TEntry">The type of the records.</typeparam>
    /// <param name="manager">The manager the records are added through.</param>
    /// <param name="moduleId">The module whose Recipes folder has the recipe.</param>
    /// <param name="recipeFileName">The recipe's file name.</param>
    /// <param name="stepName">The name of the recipe step.</param>
    /// <param name="entriesName">The member of the step that holds the records.</param>
    /// <returns>How many records were added.</returns>
    /// <exception cref="InvalidOperationException">The module has no such recipe, or the recipe has no such record.</exception>
    public async Task<int> SeedAsync<TEntry>(ICatalogManager<TEntry> manager, string moduleId, string recipeFileName, string stepName, string entriesName)
        where TEntry : CatalogItem
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentException.ThrowIfNullOrEmpty(moduleId);
        ArgumentException.ThrowIfNullOrEmpty(recipeFileName);

        var entries = await ReadAsync(moduleId, recipeFileName, stepName, entriesName);

        // The migration fails and runs again, rather than leaving a site without data it needs and no word about it.
        return entries.Count == 0
            ? throw new InvalidOperationException($"The recipe '{recipeFileName}' of '{moduleId}' has no '{stepName}' record to add.")
            : await SeedAsync(manager, entries, _logger);
    }

    /// <summary>
    /// Adds the records a site doesn't have yet, by id. One that fails its checks is logged and left out, such as a record
    /// like one the site added itself.
    /// </summary>
    /// <typeparam name="TEntry">The type of the records.</typeparam>
    /// <param name="manager">The manager the records are added through.</param>
    /// <param name="entries">The records, as a recipe writes them.</param>
    /// <param name="logger">The logger, or <see langword="null"/>.</param>
    /// <returns>How many records were added.</returns>
    public static async Task<int> SeedAsync<TEntry>(ICatalogManager<TEntry> manager, IEnumerable<JsonObject> entries, ILogger logger)
        where TEntry : CatalogItem
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(entries);

        var added = 0;

        foreach (var data in entries)
        {
            var id = data[nameof(CatalogItem.ItemId)]?.GetValue<string>();

            if (!string.IsNullOrEmpty(id) && await manager.FindByIdAsync(id) is not null)
            {
                continue;
            }

            var entry = await manager.NewAsync(data.DeepClone());

            // It keeps the recipe's id, as a recipe step does: the recipe finds it again by it.
            if (!string.IsNullOrEmpty(id) && UniqueId.IsValid(id))
            {
                entry.ItemId = id;
            }

            var validation = await manager.ValidateAsync(entry);

            if (!validation.Succeeded)
            {
                logger?.LogError("The {Type} '{Id}' of a recipe was not added: {Errors}", typeof(TEntry).Name, id, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));

                continue;
            }

            await manager.CreateAsync(entry);
            added++;
        }

        return added;
    }
}
