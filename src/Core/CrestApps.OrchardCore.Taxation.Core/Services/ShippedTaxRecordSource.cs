using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Taxation.Core.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;
using OrchardCore.Recipes.Models;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

/// <summary>
/// Compares the records of a module's recipes with the site's, by id, and adds them the way the recipe does.
/// </summary>
/// <typeparam name="TEntry">The type of the records.</typeparam>
public sealed class ShippedTaxRecordSource<TEntry> : IShippedTaxRecordSource
    where TEntry : CatalogItem
{
    private readonly ShippedTaxRecordsOptions<TEntry> _options;
    private readonly ICatalogManager<TEntry> _manager;
    private readonly CatalogRecipeSeeder _seeder;
    private readonly IStringLocalizerFactory _localizerFactory;

    /// <summary>
    /// Initializes a new instance of the <see cref="ShippedTaxRecordSource{TEntry}"/> class.
    /// </summary>
    /// <param name="options">What the list is.</param>
    /// <param name="manager">The manager of the records.</param>
    /// <param name="seeder">The reader of the recipes.</param>
    /// <param name="localizerFactory">The string localizer factory.</param>
    public ShippedTaxRecordSource(
        ShippedTaxRecordsOptions<TEntry> options,
        ICatalogManager<TEntry> manager,
        CatalogRecipeSeeder seeder,
        IStringLocalizerFactory localizerFactory)
    {
        _options = options;
        _manager = manager;
        _seeder = seeder;
        _localizerFactory = localizerFactory;
    }

    /// <inheritdoc />
    public string Id
        => _options.Id;

    /// <inheritdoc />
    public LocalizedString Name
        => _localizerFactory.Localize(_options.Name);

    /// <inheritdoc />
    public Permission Permission
        => _options.Permission;

    /// <inheritdoc />
    public async Task<ShippedIncomeTaxRules> CompareAsync(CancellationToken cancellationToken = default)
    {
        var site = (await _manager.GetAllAsync(cancellationToken)).ToDictionary(entry => entry.ItemId, StringComparer.Ordinal);
        var entries = new List<ShippedIncomeTaxEntry>();

        foreach (var recipe in _options.RecipeFileNames)
        {
            foreach (var data in await _seeder.ReadAsync(_options.ModuleId, recipe, _options.StepName, _options.EntriesName))
            {
                var shipped = data.Deserialize<TEntry>(CatalogDeploymentSerializer.Options);

                entries.Add(ShippedIncomeTaxComparison.CompareRecord(data, _options.NameOf(_localizerFactory, shipped), shipped, site.GetValueOrDefault(shipped.ItemId)));
            }
        }

        return new ShippedIncomeTaxRules { Id = Id, Name = Name.Value, Entries = entries };
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> AddAsync(ShippedIncomeTaxRules set, ICollection<string> replace, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(set);

        // Nothing is half done: once the records are being added, they all are.
        cancellationToken.ThrowIfCancellationRequested();

        var chosen = new JsonArray([.. set.Entries.Where(entry => entry.IsChosen(replace)).Select(entry => entry.Data.DeepClone())]);

        if (chosen.Count == 0)
        {
            return [];
        }

        var context = new RecipeExecutionContext
        {
            Name = _options.StepName,
            Step = new JsonObject { ["name"] = _options.StepName, [_options.EntriesName] = chosen },
        };

        await new RecordStep(_options.StepName, _options.EntriesName, _manager).ExecuteAsync(context);

        return [.. context.Errors];
    }

    // The step a recipe runs, so the same checks apply, also on a site without the Recipes feature.
    private sealed class RecordStep : CatalogRecipeStep<TEntry>
    {
        public RecordStep(string stepName, string entriesName, ICatalogManager<TEntry> manager)
            : base(stepName, entriesName, manager)
        {
        }
    }
}
