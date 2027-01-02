using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Payroll.Core.Indexes;
using CrestApps.OrchardCore.Payroll.Recipes;
using CrestApps.OrchardCore.Payroll.Services;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Payroll.Migrations;

/// <summary>
/// Creates the tables of the tax agencies and holidays and adds those of the United States from their recipe, when Payroll
/// is turned on and when a site that had it on is updated: they were in code before.
/// </summary>
internal sealed class TaxAgencyMigrations : DataMigration
{
    public const string RecipeFileName = "payroll-tax-agencies-us.recipe.json";

    private readonly CatalogRecipeSeeder _seeder;
    private readonly ITaxAgencyManager _agencies;
    private readonly ITaxHolidayManager _holidays;

    public TaxAgencyMigrations(CatalogRecipeSeeder seeder, ITaxAgencyManager agencies, ITaxHolidayManager holidays)
    {
        _seeder = seeder;
        _agencies = agencies;
        _holidays = holidays;
    }

    public async Task<int> CreateAsync()
    {
        var module = typeof(TaxAgencyMigrations).Assembly.GetName().Name;

        await TaxAgencyIndexSchema.CreateAsync(SchemaBuilder);
        await _seeder.SeedAsync(_holidays, module, RecipeFileName, PayrollConstants.TaxHolidaysRecipeStepName, TaxHolidaysRecipeStep.EntriesName);
        await _seeder.SeedAsync(_agencies, module, RecipeFileName, PayrollConstants.TaxAgenciesRecipeStepName, TaxAgenciesRecipeStep.EntriesName);

        return 1;
    }
}
