using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Taxation.Core.Models;
using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.Deployments;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Recipes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using OrchardCore.Environment.Extensions;
using OrchardCore.Recipes.Models;
using OrchardCore.Recipes.Services;

namespace CrestApps.OrchardCore.Taxation.Services;

/// <summary>
/// The income tax rules that ship with the module as recipes, one for each jurisdiction and year, and adding them to the
/// site without running a recipe.
/// </summary>
public sealed class ShippedIncomeTaxRuleCatalog
{
    private const string Prefix = "income-tax-";
    private const string Suffix = ".recipe.json";

    private readonly IIncomeTaxRuleManager _rules;
    private readonly INamedCatalogManager<TaxTable> _tables;
    private readonly IHostEnvironment _hostEnvironment;
    private readonly IExtensionManager _extensionManager;
    private readonly IEnumerable<IIncomeTaxJurisdictionProvider> _jurisdictions;

    public ShippedIncomeTaxRuleCatalog(
        IIncomeTaxRuleManager rules,
        INamedCatalogManager<TaxTable> tables,
        IHostEnvironment hostEnvironment,
        IExtensionManager extensionManager,
        IEnumerable<IIncomeTaxJurisdictionProvider> jurisdictions)
    {
        _rules = rules;
        _tables = tables;
        _hostEnvironment = hostEnvironment;
        _extensionManager = extensionManager;
        _jurisdictions = jurisdictions;
    }

    /// <summary>
    /// Lists what ships for pay dates from a year on, compared with the site's rules.
    /// </summary>
    /// <param name="fromYear">The first year.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The sets, by jurisdiction and year.</returns>
    public async Task<IReadOnlyList<ShippedIncomeTaxRules>> ListEveryAsync(int fromYear, CancellationToken cancellationToken = default)
    {
        var rules = await _rules.ListAsync(cancellationToken);
        var tables = await _tables.GetAllAsync(cancellationToken);
        var sets = new List<ShippedIncomeTaxRules>();

        foreach (var file in Files())
        {
            // The year ends the name: a file of an earlier year isn't read at all.
            if (int.TryParse(IdOf(file).Split('-')[^1], out var year) && year >= fromYear
                && ShippedIncomeTaxComparison.Compare(IdOf(file), await ReadAsync(file, cancellationToken), rules, tables) is { } set)
            {
                sets.Add(set);
            }
        }

        return [.. sets.OrderBy(set => set.Jurisdiction, StringComparer.Ordinal).ThenBy(set => set.Year)];
    }

    /// <summary>
    /// Lists the sets of the places the site pays people or has rules for, for pay dates from a year on.
    /// </summary>
    /// <param name="fromYear">The first year.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The sets, by jurisdiction and year.</returns>
    public async Task<IReadOnlyList<ShippedIncomeTaxRules>> ListUsedAsync(int fromYear, CancellationToken cancellationToken = default)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var provider in _jurisdictions)
        {
            used.UnionWith(await provider.ListAsync(cancellationToken));
        }

        // A site that pays nobody yet still has the places it has rules for.
        used.UnionWith((await _rules.ListAsync(cancellationToken)).Select(rule => string.Join('-', (rule.CollectedBy ?? rule.Jurisdiction ?? string.Empty).Split('-').Take(2))));

        return [.. (await ListEveryAsync(fromYear, cancellationToken)).Where(set => IsUsed(set, used))];
    }

    /// <summary>
    /// Finds a set, compared with the site's rules.
    /// </summary>
    /// <param name="id">The set's name, such as us-mi-2027.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The set, or <see langword="null"/>.</returns>
    public async Task<ShippedIncomeTaxRules> FindAsync(string id, CancellationToken cancellationToken = default)
        => Files().FirstOrDefault(file => string.Equals(IdOf(file), id, StringComparison.Ordinal)) is { } found
            ? ShippedIncomeTaxComparison.Compare(id, await ReadAsync(found, cancellationToken), await _rules.ListAsync(cancellationToken), await _tables.GetAllAsync(cancellationToken))
            : null;

    /// <summary>
    /// Adds what the site doesn't have of a set, and replaces of the rest only what is named.
    /// </summary>
    /// <param name="set">The set.</param>
    /// <param name="replace">The ids of the entries whose shipped figures replace the site's.</param>
    /// <returns>What was refused, in words.</returns>
    public async Task<IReadOnlyList<string>> AddAsync(ShippedIncomeTaxRules set, ICollection<string> replace)
    {
        ArgumentNullException.ThrowIfNull(set);

        var errors = new List<string>();
        var chosen = set.Entries
            .Where(entry => IsChosen(entry, replace))
            .ToLookup(entry => entry.IsTable);

        // The same steps a recipe runs, so the same checks and the same matching apply. The tables go first: a rule names them.
        await RunAsync(new TaxTableStep(_tables), TaxationDeploymentSteps.TaxTable, TaxationDeploymentSteps.TaxTableEntries, chosen[true], errors);
        await RunAsync(new IncomeTaxRulesRecipeStep(_rules), TaxationConstants.IncomeTaxRulesRecipeStepName, IncomeTaxRulesRecipeStep.EntriesName, chosen[false], errors);

        return errors;
    }

    /// <summary>
    /// Says whether adding a set adds or replaces a tax table.
    /// </summary>
    /// <param name="set">The set.</param>
    /// <param name="replace">The ids of the entries whose shipped figures replace the site's.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public static bool ChangesTables(ShippedIncomeTaxRules set, ICollection<string> replace)
    {
        ArgumentNullException.ThrowIfNull(set);

        return set.Entries.Any(entry => entry.IsTable && IsChosen(entry, replace));
    }

    private static bool IsChosen(ShippedIncomeTaxEntry entry, ICollection<string> replace)
        => entry.State == ShippedIncomeTaxState.New || (entry.State == ShippedIncomeTaxState.Different && replace?.Contains(entry.Id) == true);

    private static async Task RunAsync(IRecipeStepHandler handler, string stepName, string entriesName, IEnumerable<ShippedIncomeTaxEntry> entries, List<string> errors)
    {
        var data = new JsonArray([.. entries.Select(entry => entry.Data.DeepClone())]);

        if (data.Count == 0)
        {
            return;
        }

        var context = new RecipeExecutionContext
        {
            Name = stepName,
            Step = new JsonObject { ["name"] = stepName, [entriesName] = data },
        };

        await handler.ExecuteAsync(context);
        errors.AddRange(context.Errors);
    }

    private IEnumerable<IFileInfo> Files()
    {
        var extension = _extensionManager.GetExtension("CrestApps.OrchardCore.Taxation");

        return extension?.Exists == true
            ? _hostEnvironment.ContentRootFileProvider
                .GetDirectoryContents(Path.Combine(extension.SubPath, "Recipes"))
                .Where(file => !file.IsDirectory && file.Name.StartsWith(Prefix, StringComparison.Ordinal) && file.Name.EndsWith(Suffix, StringComparison.Ordinal))
            : [];
    }

    private static bool IsUsed(ShippedIncomeTaxRules set, HashSet<string> used)
        => used.Contains(set.Jurisdiction)
            || (!set.Jurisdiction.Contains('-', StringComparison.Ordinal) && used.Any(code => code.StartsWith(set.Jurisdiction + "-", StringComparison.OrdinalIgnoreCase)));

    private static string IdOf(IFileInfo file)
        => file.Name[Prefix.Length..^Suffix.Length];

    private static async Task<JsonNode> ReadAsync(IFileInfo file, CancellationToken cancellationToken)
    {
        await using var stream = file.CreateReadStream();

        return await JsonNode.ParseAsync(stream, cancellationToken: cancellationToken);
    }
}
