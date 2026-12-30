using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Taxation.Core.TaxForms;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Payroll.Migrations;

/// <summary>
/// Adds the United States tax forms (Forms 941, 940, 945, W-2 and 1099-NEC) when United States Payroll Filings is turned
/// on, or when a site that had it on is updated, from the United States tax forms recipe.
/// </summary>
internal sealed class UnitedStatesTaxFormsMigrations : DataMigration
{
    public const string RecipeFileName = "payroll-united-states-tax-forms.recipe.json";

    private readonly TaxFormRecipeSeeder _seeder;

    public UnitedStatesTaxFormsMigrations(TaxFormRecipeSeeder seeder)
    {
        _seeder = seeder;
    }

    /// <summary>
    /// What the forms a site got with version 1 lack: only what is named here is added, so a site keeps what it changed
    /// or removed.
    /// </summary>
    public static readonly IReadOnlyList<TaxFormUpgrade> Version2 =
    [
        // The 2026 Form W-2: codes TA, TP and TT, box 14b and the W-3's box 12a.
        new TaxFormUpgrade
        {
            Form = UnitedStatesTaxForms.FormW2,
            Fields = ["12TA", "12TP", "12TT", "14b", "W3-12a"],
            Checks = true,
            FilingInstructions = true,
            Description = "The wage and tax statement of each employee for a year (Form W-2) and their totals (Form W-3): wages, income tax, Social Security and Medicare wages and taxes, tips, the box 8, 10, 11 and 12 amounts of the pay codes that report to them, and the state and local wages and income tax of boxes 15 to 20 (W-3 boxes 16 to 19). An employee with no tax id on file is noted.",
        },
    ];

    public async Task<int> CreateAsync()
    {
        await _seeder.SeedAsync(typeof(UnitedStatesTaxFormsMigrations).Assembly.GetName().Name, RecipeFileName);

        return 2;
    }

    public async Task<int> UpdateFrom1Async()
    {
        await _seeder.UpgradeAsync(typeof(UnitedStatesTaxFormsMigrations).Assembly.GetName().Name, RecipeFileName, Version2);

        return 2;
    }
}

/// <summary>
/// Adds the Canadian tax forms (T4 and RL-1) when Canada Payroll Filings is turned on, or when a site that had it on is
/// updated, from the Canada tax forms recipe.
/// </summary>
internal sealed class CanadaTaxFormsMigrations : DataMigration
{
    public const string RecipeFileName = "payroll-canada-tax-forms.recipe.json";

    private readonly TaxFormRecipeSeeder _seeder;

    public CanadaTaxFormsMigrations(TaxFormRecipeSeeder seeder)
    {
        _seeder = seeder;
    }

    public async Task<int> CreateAsync()
    {
        await _seeder.SeedAsync(typeof(UnitedStatesTaxFormsMigrations).Assembly.GetName().Name, RecipeFileName);

        return 1;
    }
}
