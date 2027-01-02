using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Indexes;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Recipes;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Services;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Payroll.LocalTaxes.Migrations;

/// <summary>
/// Creates the table of how each state's local tax codes are found and adds the records of the United States from their recipe, when the feature is
/// turned on and when a site that had it on is updated: they were in code before.
/// </summary>
internal sealed class LocalTaxCodeRuleMigrations : DataMigration
{
    public const string RecipeFileName = "payroll-local-tax-codes-us.recipe.json";

    private readonly CatalogRecipeSeeder _seeder;
    private readonly ILocalTaxCodeRuleManager _manager;

    public LocalTaxCodeRuleMigrations(CatalogRecipeSeeder seeder, ILocalTaxCodeRuleManager manager)
    {
        _seeder = seeder;
        _manager = manager;
    }

    public async Task<int> CreateAsync()
    {
        await LocalTaxCodeRuleIndexSchema.CreateAsync(SchemaBuilder);
        await _seeder.SeedAsync(_manager, typeof(LocalTaxCodeRuleMigrations).Assembly.GetName().Name, RecipeFileName, LocalTaxesConstants.CodeRulesRecipeStepName, LocalTaxCodeRulesRecipeStep.EntriesName);

        return 1;
    }
}
