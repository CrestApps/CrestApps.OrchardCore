using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.Recipes;
using CrestApps.OrchardCore.Taxation.Services;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Taxation.Migrations;

/// <summary>
/// Creates the table of the taxes a site is expected to have rules for.
/// </summary>
internal sealed class IncomeTaxCoverageMigrations : DataMigration
{
    public async Task<int> CreateAsync()
    {
        await IncomeTaxCoverageIndexSchema.CreateAsync(SchemaBuilder);

        return 1;
    }
}

/// <summary>
/// Adds the taxes to expect in the United States from their recipe, when the feature is turned on and when a site that had
/// it on is updated: they were in code before.
/// </summary>
internal sealed class UnitedStatesCoverageMigrations : DataMigration
{
    private readonly CatalogRecipeSeeder _seeder;
    private readonly IIncomeTaxCoverageManager _manager;

    public UnitedStatesCoverageMigrations(CatalogRecipeSeeder seeder, IIncomeTaxCoverageManager manager)
    {
        _seeder = seeder;
        _manager = manager;
    }

    public async Task<int> CreateAsync()
    {
        await _seeder.SeedAsync(_manager, typeof(UnitedStatesCoverageMigrations).Assembly.GetName().Name, "payroll-tax-expected-us.recipe.json", TaxationConstants.IncomeTaxCoverageRecipeStepName, IncomeTaxCoverageRecipeStep.EntriesName);

        return 1;
    }
}

/// <summary>
/// Adds the taxes to expect in Canada from their recipe, when the feature is turned on and when a site that had it on is
/// updated: they were in code before.
/// </summary>
internal sealed class CanadaCoverageMigrations : DataMigration
{
    private readonly CatalogRecipeSeeder _seeder;
    private readonly IIncomeTaxCoverageManager _manager;

    public CanadaCoverageMigrations(CatalogRecipeSeeder seeder, IIncomeTaxCoverageManager manager)
    {
        _seeder = seeder;
        _manager = manager;
    }

    public async Task<int> CreateAsync()
    {
        await _seeder.SeedAsync(_manager, typeof(CanadaCoverageMigrations).Assembly.GetName().Name, "payroll-tax-expected-canada.recipe.json", TaxationConstants.IncomeTaxCoverageRecipeStepName, IncomeTaxCoverageRecipeStep.EntriesName);

        return 1;
    }
}
