using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Payroll.Recipes;
using CrestApps.OrchardCore.Payroll.Services;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Payroll.Migrations;

/// <summary>
/// Adds the Canadian tax agencies and employer levies from their recipe, when Canada Payroll Filings is turned on and when
/// a site that had it on is updated: they were in code before.
/// </summary>
internal sealed class CanadaTaxAgencyMigrations : DataMigration
{
    public const string RecipeFileName = "payroll-tax-agencies-canada.recipe.json";

    private readonly CatalogRecipeSeeder _seeder;
    private readonly ITaxAgencyManager _agencies;

    public CanadaTaxAgencyMigrations(CatalogRecipeSeeder seeder, ITaxAgencyManager agencies)
    {
        _seeder = seeder;
        _agencies = agencies;
    }

    public async Task<int> CreateAsync()
    {
        await _seeder.SeedAsync(_agencies, typeof(CanadaTaxAgencyMigrations).Assembly.GetName().Name, RecipeFileName, PayrollConstants.TaxAgenciesRecipeStepName, TaxAgenciesRecipeStep.EntriesName);

        return 1;
    }
}
