using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Payroll.Core.Indexes;
using CrestApps.OrchardCore.Payroll.Recipes;
using CrestApps.OrchardCore.Payroll.Services;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Payroll.Migrations;

/// <summary>
/// Creates the table of the occupations whose tips qualify and adds the records of the United States from their recipe, when the feature is
/// turned on and when a site that had it on is updated: they were in code before.
/// </summary>
internal sealed class TippedOccupationMigrations : DataMigration
{
    public const string RecipeFileName = "payroll-tipped-occupations-us.recipe.json";

    private readonly CatalogRecipeSeeder _seeder;
    private readonly ITippedOccupationManager _manager;

    public TippedOccupationMigrations(CatalogRecipeSeeder seeder, ITippedOccupationManager manager)
    {
        _seeder = seeder;
        _manager = manager;
    }

    public async Task<int> CreateAsync()
    {
        await TippedOccupationIndexSchema.CreateAsync(SchemaBuilder);
        await _seeder.SeedAsync(_manager, typeof(TippedOccupationMigrations).Assembly.GetName().Name, RecipeFileName, PayrollConstants.TippedOccupationsRecipeStepName, TippedOccupationsRecipeStep.EntriesName);

        return 1;
    }
}
