using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.Recipes;
using CrestApps.OrchardCore.Taxation.Services;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Taxation.Migrations;

/// <summary>
/// Creates the table of the agreements between states.
/// </summary>
internal sealed class IncomeTaxReciprocityMigrations : DataMigration
{
    public async Task<int> CreateAsync()
    {
        await IncomeTaxReciprocityIndexSchema.CreateAsync(SchemaBuilder);

        return 1;
    }
}

/// <summary>
/// Adds the agreements between the states of the United States from their recipe, when the feature is turned on and when a
/// site that had it on is updated: they were in code before.
/// </summary>
internal sealed class UnitedStatesReciprocityMigrations : DataMigration
{
    public const string RecipeFileName = "payroll-tax-reciprocity-us.recipe.json";

    private readonly CatalogRecipeSeeder _seeder;
    private readonly IIncomeTaxReciprocityManager _manager;

    public UnitedStatesReciprocityMigrations(CatalogRecipeSeeder seeder, IIncomeTaxReciprocityManager manager)
    {
        _seeder = seeder;
        _manager = manager;
    }

    public async Task<int> CreateAsync()
    {
        await _seeder.SeedAsync(_manager, typeof(UnitedStatesReciprocityMigrations).Assembly.GetName().Name, RecipeFileName, TaxationConstants.IncomeTaxReciprocityRecipeStepName, IncomeTaxReciprocityRecipeStep.EntriesName);

        return 1;
    }
}
