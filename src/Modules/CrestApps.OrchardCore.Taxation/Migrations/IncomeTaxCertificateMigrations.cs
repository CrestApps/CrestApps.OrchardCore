using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.Recipes;
using CrestApps.OrchardCore.Taxation.Services;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Taxation.Migrations;

/// <summary>
/// Creates the table of the withholding certificates.
/// </summary>
internal sealed class IncomeTaxCertificateMigrations : DataMigration
{
    public async Task<int> CreateAsync()
    {
        await IncomeTaxCertificateIndexSchema.CreateAsync(SchemaBuilder);

        return 1;
    }
}

/// <summary>
/// Adds the withholding certificates of the United States from their recipe, when the feature is turned on and when a site that had
/// it on is updated: they were in code before.
/// </summary>
internal sealed class UnitedStatesCertificateMigrations : DataMigration
{
    private readonly CatalogRecipeSeeder _seeder;
    private readonly IIncomeTaxCertificateManager _manager;

    public UnitedStatesCertificateMigrations(CatalogRecipeSeeder seeder, IIncomeTaxCertificateManager manager)
    {
        _seeder = seeder;
        _manager = manager;
    }

    public async Task<int> CreateAsync()
    {
        await _seeder.SeedAsync(_manager, typeof(UnitedStatesCertificateMigrations).Assembly.GetName().Name, "payroll-tax-certificates-us.recipe.json", TaxationConstants.IncomeTaxCertificateRecipeStepName, IncomeTaxCertificateRecipeStep.EntriesName);

        return 1;
    }
}

/// <summary>
/// Adds the withholding certificates of Canada from their recipe, when the feature is turned on and when a site that had it on is
/// updated: they were in code before.
/// </summary>
internal sealed class CanadaCertificateMigrations : DataMigration
{
    private readonly CatalogRecipeSeeder _seeder;
    private readonly IIncomeTaxCertificateManager _manager;

    public CanadaCertificateMigrations(CatalogRecipeSeeder seeder, IIncomeTaxCertificateManager manager)
    {
        _seeder = seeder;
        _manager = manager;
    }

    public async Task<int> CreateAsync()
    {
        await _seeder.SeedAsync(_manager, typeof(CanadaCertificateMigrations).Assembly.GetName().Name, "payroll-tax-certificates-canada.recipe.json", TaxationConstants.IncomeTaxCertificateRecipeStepName, IncomeTaxCertificateRecipeStep.EntriesName);

        return 1;
    }
}
