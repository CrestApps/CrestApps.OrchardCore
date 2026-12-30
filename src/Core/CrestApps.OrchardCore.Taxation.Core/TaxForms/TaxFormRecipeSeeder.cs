using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Extensions;

namespace CrestApps.OrchardCore.Taxation.Core.TaxForms;

/// <summary>
/// Adds the tax forms of a module's tax forms recipe (its Recipes folder) that a site doesn't have yet, by name, without
/// running the recipe's other steps: a feature's migration uses it, so turning the feature on, or updating a site that
/// had it on, gives the forms, and the same recipe stays on the Recipes page to put them back. Payroll's country
/// features seed their forms with it, and Tax Returns its generic return.
/// </summary>
public sealed class TaxFormRecipeSeeder
{
    private readonly ITaxFormManager _forms;
    private readonly IHostEnvironment _hostEnvironment;
    private readonly IExtensionManager _extensionManager;
    private readonly ILogger _logger;

    public TaxFormRecipeSeeder(
        ITaxFormManager forms,
        IHostEnvironment hostEnvironment,
        IExtensionManager extensionManager,
        ILogger<TaxFormRecipeSeeder> logger)
    {
        _forms = forms;
        _hostEnvironment = hostEnvironment;
        _extensionManager = extensionManager;
        _logger = logger;
    }

    /// <summary>
    /// Gets the tax forms a recipe adds: the entries of its TaxForms steps.
    /// </summary>
    /// <param name="recipe">The recipe.</param>
    /// <returns>The forms.</returns>
    public static IEnumerable<JsonObject> Forms(JsonNode recipe)
        => (recipe?["steps"] as JsonArray ?? [])
            .OfType<JsonObject>()
            .Where(step => string.Equals(step["name"]?.GetValue<string>(), TaxationConstants.TaxFormsRecipeStepName, StringComparison.OrdinalIgnoreCase))
            .SelectMany(step => (step["Forms"] as JsonArray ?? []).OfType<JsonObject>());

    /// <summary>
    /// Adds the forms of a module's recipe that the site doesn't have yet.
    /// </summary>
    /// <param name="moduleId">The module whose Recipes folder has the recipe, such as CrestApps.OrchardCore.Payroll.</param>
    /// <param name="recipeFileName">The recipe's file name in the module's Recipes folder.</param>
    /// <returns>The forms added.</returns>
    public async Task<IReadOnlyList<TaxForm>> SeedAsync(string moduleId, string recipeFileName)
        => await SeedAsync(_forms, await ReadAsync(moduleId, recipeFileName), _logger);

    /// <summary>
    /// Brings the forms a site already has up to date with a newer version of a module's recipe, as
    /// <see cref="UpgradeAsync(ITaxFormManager, IEnumerable{JsonObject}, IEnumerable{TaxFormUpgrade}, ILogger)"/> does.
    /// </summary>
    /// <param name="moduleId">The module whose Recipes folder has the recipe, such as CrestApps.OrchardCore.Payroll.</param>
    /// <param name="recipeFileName">The recipe's file name in the module's Recipes folder.</param>
    /// <param name="upgrades">What each form gets.</param>
    /// <returns>The forms changed or added.</returns>
    public async Task<IReadOnlyList<TaxForm>> UpgradeAsync(string moduleId, string recipeFileName, IEnumerable<TaxFormUpgrade> upgrades)
        => await UpgradeAsync(_forms, await ReadAsync(moduleId, recipeFileName), upgrades, _logger);

    // The forms of a module's recipe, or none when the recipe is not there.
    private async Task<IReadOnlyList<JsonObject>> ReadAsync(string moduleId, string recipeFileName)
    {
        ArgumentException.ThrowIfNullOrEmpty(moduleId);
        ArgumentException.ThrowIfNullOrEmpty(recipeFileName);

        // The module's files, embedded in it, are under its sub path of the content root, as Orchard's recipe migrator
        // reads a migration recipe.
        var extension = _extensionManager.GetExtension(moduleId);
        var file = extension?.Exists == true
            ? _hostEnvironment.ContentRootFileProvider.GetFileInfo(Path.Combine(extension.SubPath, "Recipes", recipeFileName))
            : null;

        if (file?.Exists != true)
        {
            _logger.LogWarning("The tax forms recipe '{Recipe}' of '{Module}' was not found; no tax form was added.", recipeFileName, moduleId);

            return [];
        }

        JsonNode recipe;

        await using (var stream = file.CreateReadStream())
        {
            recipe = await JsonNode.ParseAsync(stream);
        }

        return [.. Forms(recipe)];
    }

    /// <summary>
    /// Brings the forms a site already has up to date with a newer version of a recipe, without undoing what the site
    /// changed: only the fields, yearly values and checks an upgrade names are added, each when the form has none of its
    /// name; a formula, a check's formula or a text is replaced only while it is still the one shipped before; and a form
    /// the upgrade says is new is added when the site has none of its name. A form the site removed stays removed. A form
    /// that would fail its checks is logged and left as it was.
    /// </summary>
    /// <param name="manager">The tax form manager.</param>
    /// <param name="forms">The forms of the newer recipe.</param>
    /// <param name="upgrades">What each form gets.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The forms changed or added.</returns>
    public static async Task<IReadOnlyList<TaxForm>> UpgradeAsync(ITaxFormManager manager, IEnumerable<JsonObject> forms, IEnumerable<TaxFormUpgrade> upgrades, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(forms);
        ArgumentNullException.ThrowIfNull(upgrades);

        var shipped = forms.ToList();
        var changed = new List<TaxForm>();

        foreach (var upgrade in upgrades)
        {
            var data = shipped.FirstOrDefault(candidate => string.Equals(candidate["Name"]?.GetValue<string>(), upgrade.Form, StringComparison.OrdinalIgnoreCase));

            if (data is null)
            {
                continue;
            }

            if (upgrade.IsNew)
            {
                changed.AddRange(await SeedAsync(manager, [data], logger));

                continue;
            }

            if (await manager.FindByNameAsync(upgrade.Form) is not { } form)
            {
                continue;
            }

            var source = data.Deserialize<TaxForm>(CatalogDeploymentSerializer.Options);

            if (!Apply(form, source, upgrade))
            {
                continue;
            }

            var validation = await manager.ValidateAsync(form);

            if (!validation.Succeeded)
            {
                logger?.LogError("The tax form '{Form}' was not brought up to date, because it would fail its checks: {Errors}", upgrade.Form, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));

                continue;
            }

            await manager.UpdateAsync(form);
            changed.Add(form);
        }

        return changed;
    }

    // Puts what the upgrade names in a form; the form is a copy the store made for this session, and is only kept by UpdateAsync.
    private static bool Apply(TaxForm form, TaxForm source, TaxFormUpgrade upgrade)
    {
        var changed = false;

        foreach (var number in upgrade.Fields)
        {
            foreach (var field in source.Fields.Where(field => field.Number == number))
            {
                if (form.Fields.Any(existing => existing.Level == field.Level && string.Equals(existing.Number, number, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                // After the field it follows in the recipe, when the form still has that one.
                var index = source.Fields.IndexOf(field);
                var before = source.Fields.Take(index).Reverse()
                    .Select(previous => form.Fields.FirstOrDefault(existing => existing.Level == previous.Level && existing.Number == previous.Number))
                    .FirstOrDefault(existing => existing is not null);

                form.Fields.Insert(before is null ? form.Fields.Count : form.Fields.IndexOf(before) + 1, field);
                changed = true;
            }
        }

        foreach (var (number, was) in upgrade.Formulas)
        {
            var field = source.Fields.FirstOrDefault(field => field.Number == number);
            var existing = field is null ? null : form.Fields.FirstOrDefault(candidate => candidate.Level == field.Level && candidate.Number == number);

            if (existing is not null && string.Equals(existing.Formula, was, StringComparison.Ordinal))
            {
                existing.Formula = field.Formula;
                changed = true;
            }
        }

        foreach (var (number, was) in upgrade.Labels)
        {
            var field = source.Fields.FirstOrDefault(field => field.Number == number);
            var existing = field is null ? null : form.Fields.FirstOrDefault(candidate => candidate.Level == field.Level && candidate.Number == number);

            if (existing is not null && !string.Equals(existing.Label, field.Label, StringComparison.Ordinal) && string.Equals(existing.Label, was, StringComparison.Ordinal))
            {
                existing.Label = field.Label;
                changed = true;
            }
        }

        foreach (var name in upgrade.Values)
        {
            foreach (var value in source.Values.Where(value => string.Equals(value.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                if (form.Values.FirstOrDefault(existing => string.Equals(existing.Name, name, StringComparison.OrdinalIgnoreCase) && existing.Year == value.Year) is not { } existing)
                {
                    form.Values.Add(value);
                    changed = true;
                }
                else if (value.Yearly && !existing.Yearly)
                {
                    // The site keeps its amount; that it is set each year is new.
                    existing.Yearly = true;
                    changed = true;
                }
            }
        }

        if (upgrade.Checks)
        {
            foreach (var check in source.Checks.Where(check => !form.Checks.Any(existing => string.Equals(existing.Condition, check.Condition, StringComparison.Ordinal))))
            {
                form.Checks.Add(check);
                changed = true;
            }
        }

        if (upgrade.FilingInstructions && form.FilingInstructions is null && form.FilingUrl is null && (source.FilingInstructions is not null || source.FilingUrl is not null))
        {
            form.FilingInstructions = source.FilingInstructions;
            form.FilingUrl = source.FilingUrl;
            changed = true;
        }

        if (upgrade.Configure?.Invoke(form) == true)
        {
            changed = true;
        }

        if (upgrade.Description is not null && string.Equals(form.Description, upgrade.Description, StringComparison.Ordinal))
        {
            form.Description = source.Description;
            changed = true;
        }

        return changed;
    }

    /// <summary>
    /// Adds the forms that a site doesn't have yet, by name; a form that fails its checks is logged and left out.
    /// </summary>
    /// <param name="manager">The tax form manager.</param>
    /// <param name="forms">The forms, as a recipe writes them.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The forms added.</returns>
    public static async Task<IReadOnlyList<TaxForm>> SeedAsync(ITaxFormManager manager, IEnumerable<JsonObject> forms, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(forms);

        var added = new List<TaxForm>();

        foreach (var data in forms)
        {
            var name = data["Name"]?.GetValue<string>();

            if (string.IsNullOrWhiteSpace(name) || await manager.FindByNameAsync(name) is not null)
            {
                continue;
            }

            var form = await manager.NewAsync(data.DeepClone());
            var validation = await manager.ValidateAsync(form);

            if (!validation.Succeeded)
            {
                logger?.LogError("The tax form '{Form}' was not added: {Errors}", name, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));

                continue;
            }

            await manager.CreateAsync(form);
            added.Add(form);
        }

        return added;
    }
}

/// <summary>
/// What a form a site already has gets from a newer version of the recipe that added it: a migration names each new
/// thing, so what a site removed or changed on purpose is not put back.
/// </summary>
public sealed class TaxFormUpgrade
{
    /// <summary>Gets the form's stored name, such as US-W2.</summary>
    public required string Form { get; init; }

    /// <summary>Gets whether the recipe did not have the form before, so a site without it gets it.</summary>
    public bool IsNew { get; init; }

    /// <summary>Gets the numbers of the fields the recipe did not have before.</summary>
    public IReadOnlyList<string> Fields { get; init; } = [];

    /// <summary>
    /// Gets the fields whose formula the recipe changed, each with the formula shipped before: a site's own formula is
    /// kept.
    /// </summary>
    public IReadOnlyDictionary<string, string> Formulas { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>
    /// Gets the fields whose label the recipe changed, each with the label shipped before: a site's own label is kept.
    /// </summary>
    public IReadOnlyDictionary<string, string> Labels { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Gets the names of the yearly values the recipe has years for it did not have before.</summary>
    public IReadOnlyList<string> Values { get; init; } = [];

    /// <summary>Gets whether every check of the recipe is new to the form.</summary>
    public bool Checks { get; init; }

    /// <summary>Gets whether the form gets the recipe's text on how it is filed, when it has none.</summary>
    public bool FilingInstructions { get; init; }

    /// <summary>
    /// Gets what else the form gets, such as a setting of its source, or <see langword="null"/>: it says whether it
    /// changed the form.
    /// </summary>
    public Func<TaxForm, bool> Configure { get; init; }

    /// <summary>Gets the description shipped before, replaced by the recipe's while the form still has it.</summary>
    public string Description { get; init; }
}
