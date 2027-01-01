using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Payroll.Core.Indexes;
using CrestApps.OrchardCore.Payroll.Recipes;
using CrestApps.OrchardCore.Payroll.Services;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Payroll.Migrations;

/// <summary>
/// Creates the table of the layouts of the agencies' files and adds the records of the United States from their recipes, when the feature is
/// turned on and when a site that had it on is updated: they were in code before.
/// </summary>
internal sealed class PayrollFileLayoutMigrations : DataMigration
{
    public static readonly IReadOnlyList<string> RecipeFileNames =
    [
        "payroll-file-layouts-us-w2.recipe.json",
        "payroll-file-layouts-us-wages.recipe.json",
        "payroll-file-layouts-us-1099.recipe.json",
    ];

    private readonly CatalogRecipeSeeder _seeder;
    private readonly IPayrollFileLayoutManager _manager;

    public PayrollFileLayoutMigrations(CatalogRecipeSeeder seeder, IPayrollFileLayoutManager manager)
    {
        _seeder = seeder;
        _manager = manager;
    }

    public async Task<int> CreateAsync()
    {
        await PayrollFileLayoutIndexSchema.CreateAsync(SchemaBuilder);

        foreach (var recipe in RecipeFileNames)
        {
            await _seeder.SeedAsync(_manager, typeof(PayrollFileLayoutMigrations).Assembly.GetName().Name, recipe, PayrollConstants.PayrollFileLayoutsRecipeStepName, PayrollFileLayoutsRecipeStep.EntriesName);
        }

        return 1;
    }
}
