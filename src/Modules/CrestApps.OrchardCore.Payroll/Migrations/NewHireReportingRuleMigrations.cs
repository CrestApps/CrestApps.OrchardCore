using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Payroll.Core.Indexes;
using CrestApps.OrchardCore.Payroll.Recipes;
using CrestApps.OrchardCore.Payroll.Services;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Payroll.Migrations;

/// <summary>
/// Creates the table of the days to report a new hire and adds the records of the United States from their recipe, when the feature is
/// turned on and when a site that had it on is updated: they were in code before.
/// </summary>
internal sealed class NewHireReportingRuleMigrations : DataMigration
{
    public const string RecipeFileName = "payroll-new-hire-rules-us.recipe.json";

    private readonly CatalogRecipeSeeder _seeder;
    private readonly INewHireReportingRuleManager _manager;

    public NewHireReportingRuleMigrations(CatalogRecipeSeeder seeder, INewHireReportingRuleManager manager)
    {
        _seeder = seeder;
        _manager = manager;
    }

    public async Task<int> CreateAsync()
    {
        await NewHireReportingRuleIndexSchema.CreateAsync(SchemaBuilder);
        await _seeder.SeedAsync(_manager, typeof(NewHireReportingRuleMigrations).Assembly.GetName().Name, RecipeFileName, PayrollConstants.NewHireReportingRulesRecipeStepName, NewHireReportingRulesRecipeStep.EntriesName);

        return 1;
    }
}
