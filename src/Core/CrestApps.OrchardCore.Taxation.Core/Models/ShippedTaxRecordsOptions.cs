using System.Text.Json.Serialization;
using CrestApps.Core.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Taxation.Core.Models;

/// <summary>
/// A list of records a module adds from a recipe, such as the tax agencies, as Payroll tax updates offers it.
/// </summary>
/// <typeparam name="TEntry">The type of the records.</typeparam>
public sealed class ShippedTaxRecordsOptions<TEntry>
    where TEntry : CatalogItem
{
    /// <summary>
    /// Gets the name it is chosen by in an address, such as tax-agencies-us.
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// Gets what the list is called, as its own page is, with the country.
    /// </summary>
    [JsonIgnore]
    public required LocalizationSource Name { get; init; }

    /// <summary>
    /// Gets the permission its own page needs.
    /// </summary>
    public required Permission Permission { get; init; }

    /// <summary>
    /// Gets the module whose Recipes folder has the recipes.
    /// </summary>
    public required string ModuleId { get; init; }

    /// <summary>
    /// Gets the recipes.
    /// </summary>
    public required IReadOnlyList<string> RecipeFileNames { get; init; }

    /// <summary>
    /// Gets the name of the recipe step.
    /// </summary>
    public required string StepName { get; init; }

    /// <summary>
    /// Gets the member of the step that holds the records.
    /// </summary>
    public required string EntriesName { get; init; }

    /// <summary>
    /// Gets what a record is called, in the person's language.
    /// </summary>
    public required Func<IStringLocalizerFactory, TEntry, string> NameOf { get; init; }
}
