using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Payroll.Core.Indexes;
using CrestApps.OrchardCore.Payroll.Recipes;
using CrestApps.OrchardCore.Payroll.Services;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Payroll.Migrations;

/// <summary>
/// Creates the table of the limits of garnishment orders and adds the federal ones from their recipe, when Garnishments is
/// turned on and when a site that had it on is updated: they were in code before.
/// </summary>
internal sealed class GarnishmentLimitMigrations : DataMigration
{
    public const string RecipeFileName = "payroll-garnishment-limits-us.recipe.json";

    private readonly CatalogRecipeSeeder _seeder;
    private readonly IGarnishmentLimitManager _manager;

    public GarnishmentLimitMigrations(CatalogRecipeSeeder seeder, IGarnishmentLimitManager manager)
    {
        _seeder = seeder;
        _manager = manager;
    }

    public async Task<int> CreateAsync()
    {
        await GarnishmentLimitIndexSchema.CreateAsync(SchemaBuilder);
        await _seeder.SeedAsync(_manager, typeof(GarnishmentLimitMigrations).Assembly.GetName().Name, RecipeFileName, PayrollConstants.GarnishmentLimitsRecipeStepName, GarnishmentLimitsRecipeStep.EntriesName);

        return 1;
    }
}
