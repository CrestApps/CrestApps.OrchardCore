using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Taxation.Core.UnitedStates;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Taxation.Migrations;

/// <summary>
/// Gives the federal income tax rules a site already has the hours and the premium of qualified overtime, from the
/// shipped recipe: they were in code before. A rule that has them is left as it is.
/// </summary>
internal sealed class QualifiedOvertimeMigrations : DataMigration
{
    private const string RecipeFileName = "income-tax-united-states-2026.recipe.json";

    private readonly CatalogRecipeSeeder _seeder;
    private readonly IIncomeTaxRuleManager _manager;

    public QualifiedOvertimeMigrations(CatalogRecipeSeeder seeder, IIncomeTaxRuleManager manager)
    {
        _seeder = seeder;
        _manager = manager;
    }

    public async Task<int> CreateAsync()
    {
        var rules = (await _manager.ListAsync()).Where(rule => string.Equals(rule.Method, UnitedStatesIncomeTax.FormW4Method, StringComparison.OrdinalIgnoreCase)).ToList();

        if (rules.Count == 0)
        {
            return 1;
        }

        var shipped = (await _seeder.ReadAsync(typeof(QualifiedOvertimeMigrations).Assembly.GetName().Name, RecipeFileName, TaxationConstants.IncomeTaxRulesRecipeStepName, "Rules"))
            .FirstOrDefault(rule => string.Equals(rule[nameof(IncomeTaxRule.Method)]?.GetValue<string>(), UnitedStatesIncomeTax.FormW4Method, StringComparison.OrdinalIgnoreCase))
            ?[nameof(IncomeTaxRule.Parameters)]
            ?? throw new InvalidOperationException($"The recipe '{RecipeFileName}' has no federal income tax rule.");

        foreach (var rule in rules)
        {
            if (Complete(rule, shipped[UnitedStatesIncomeTax.QualifiedOvertimeHours].GetValue<decimal>(), shipped[UnitedStatesIncomeTax.QualifiedOvertimePremium].GetValue<decimal>()))
            {
                await _manager.UpdateAsync(rule);
            }
        }

        return 1;
    }

    /// <summary>
    /// Adds the figures a rule doesn't have.
    /// </summary>
    internal static bool Complete(IncomeTaxRule rule, decimal hours, decimal premium)
        => rule.Parameters.TryAdd(UnitedStatesIncomeTax.QualifiedOvertimeHours, hours) | rule.Parameters.TryAdd(UnitedStatesIncomeTax.QualifiedOvertimePremium, premium);
}
