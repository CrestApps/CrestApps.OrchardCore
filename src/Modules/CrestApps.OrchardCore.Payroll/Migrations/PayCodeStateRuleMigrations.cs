using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Payroll.Core.Indexes;
using CrestApps.OrchardCore.Payroll.Recipes;
using CrestApps.OrchardCore.Payroll.Services;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Payroll.Migrations;

/// <summary>
/// Creates the table of the pay a state counts differently and adds the records of the United States from their recipe, when the feature is
/// turned on and when a site that had it on is updated: they were in code before.
/// </summary>
internal sealed class PayCodeStateRuleMigrations : DataMigration
{
    public const string RecipeFileName = "payroll-state-pay-rules-us.recipe.json";

    private readonly CatalogRecipeSeeder _seeder;
    private readonly IPayCodeStateRuleManager _manager;

    public PayCodeStateRuleMigrations(CatalogRecipeSeeder seeder, IPayCodeStateRuleManager manager)
    {
        _seeder = seeder;
        _manager = manager;
    }

    public async Task<int> CreateAsync()
    {
        await PayCodeStateRuleIndexSchema.CreateAsync(SchemaBuilder);
        await _seeder.SeedAsync(_manager, typeof(PayCodeStateRuleMigrations).Assembly.GetName().Name, RecipeFileName, PayrollConstants.PayCodeStateRulesRecipeStepName, PayCodeStateRulesRecipeStep.EntriesName);

        return 1;
    }
}
