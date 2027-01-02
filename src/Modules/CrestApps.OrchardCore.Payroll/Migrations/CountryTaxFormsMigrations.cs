using CrestApps.Core;
using CrestApps.OrchardCore.Payroll.Core.Canada;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Taxation.Core.TaxForms;
using CrestApps.OrchardCore.Taxation.Models;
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
            Formulas = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["3"] = "GREATEST(0, TAXABLE('US-SS-EE') - PAYKIND('Tips'))",
                ["7"] = "LEAST(PAYKIND('Tips'), TAXABLE('US-SS-EE'))",
            },
            Fields = ["12TA", "12TP", "12TT", "14b", "W3-12a"],
            Checks = true,
            FilingInstructions = true,
            Description = "The wage and tax statement of each employee for a year (Form W-2) and their totals (Form W-3): wages, income tax, Social Security and Medicare wages and taxes, tips, the box 8, 10, 11 and 12 amounts of the pay codes that report to them, and the state and local wages and income tax of boxes 15 to 20 (W-3 boxes 16 to 19). An employee with no tax id on file is noted.",
        },

        // The December 2026 Form 1099-NEC: tips, their occupations and overtime.
        new TaxFormUpgrade
        {
            Form = UnitedStatesTaxForms.Form1099Nec,
            Fields = ["1b", "1c", "1d"],
            Labels = new Dictionary<string, string>(StringComparer.Ordinal) { ["1"] = "1 Nonemployee compensation" },
            Values = ["ReportingThreshold"],
            Checks = true,
            FilingInstructions = true,
            Description = "Form 1099-NEC of each contractor paid at least the year's reporting threshold (2,000 from 2026, 600 before) or withheld on, and the Form 1096 count and totals: box 1 the contractor's payments, box 4 the backup withholding. A contractor with no tax id on file is noted.",
            Configure = form =>
            {
                var settings = form.GetPayrollSettings();

                if (settings.ListJurisdictionAmounts)
                {
                    return false;
                }

                settings.ListJurisdictionAmounts = true;
                form.Put(settings);

                return true;
            },
        },

        // Farm workers have their own form, and an employer told to files Form 944 in place of Form 941.
        new TaxFormUpgrade
        {
            Form = UnitedStatesTaxForms.Form941,
            Formulas = new Dictionary<string, string>(StringComparer.Ordinal) { ["5b"] = "PAYKIND('Tips')" },
            Checks = true,
            FilingInstructions = true,
            Description = "The employer's quarterly federal tax return: wages, income tax withheld, Social Security and Medicare wages and taxes (both sides, at the form's rates), the fractions-of-cents adjustment, the deposits and the balance.",
            Configure = form =>
            {
                var settings = form.GetPayrollSettings();

                if (settings.Workers != PayrollTaxFormWorkers.Employees)
                {
                    return false;
                }

                settings.Workers = PayrollTaxFormWorkers.NonfarmEmployees;
                form.Put(settings);

                return true;
            },
        },
        new TaxFormUpgrade { Form = UnitedStatesTaxForms.Form943, IsNew = true },
        new TaxFormUpgrade { Form = UnitedStatesTaxForms.Form944, IsNew = true },

        // Form 940's adjustments, Schedule A and the liability of each quarter.
        new TaxFormUpgrade
        {
            Form = UnitedStatesTaxForms.Form940,
            Fields = ["A.guessed", "9", "10", "11", "16a", "16b", "16c", "16d", "17"],
            Formulas = new Dictionary<string, string>(StringComparer.Ordinal) { ["3"] = "GROSS()", ["12"] = "[8]" },
            Values = ["CreditReduction.CA"],
            Checks = true,
            FilingInstructions = true,
            Description = "The employer's annual federal unemployment (FUTA) return: payments to employees, the part exempt or over each person's wage base, the taxable wages, the tax at the federal rule's rate, the deposits and the balance.",
            Configure = PutLineFiveInOrder,
        },
    ];

    // Form 940 was shipped with line 5 before line 3. It moves only while it is still first and lines 3 and 4 don't use it.
    private static bool PutLineFiveInOrder(TaxForm form)
    {
        var five = form.Fields.FirstOrDefault();
        var three = form.Fields.FirstOrDefault(field => field.Number == "3");
        var four = form.Fields.FirstOrDefault(field => field.Number == "4");

        if (five?.Number != "5" || three is null || four is null || new[] { three, four }.Any(field => field.Formula?.Contains("[5]", StringComparison.Ordinal) == true))
        {
            return false;
        }

        form.Fields.Remove(five);
        form.Fields.Insert(form.Fields.IndexOf(four) + 1, five);

        return true;
    }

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

    /// <summary>What the forms a site got with version 1 lack.</summary>
    public static readonly IReadOnlyList<TaxFormUpgrade> Version2 =
    [
        new TaxFormUpgrade { Form = CanadaTaxForms.FormT4, Values = ["MaximumInsurableEarnings", "MaximumPensionableEarnings"] },
    ];

    /// <summary>What the forms a site got with version 2 lack.</summary>
    public static readonly IReadOnlyList<TaxFormUpgrade> Version3 =
    [
        new TaxFormUpgrade
        {
            Form = CanadaTaxForms.FormRl1,
            Fields = ["LabourStandards", "WorkforceSkills"],
            Formulas = new Dictionary<string, string>(StringComparer.Ordinal) { ["Owed"] = "[B.A] + [B.B] + [E] + [H] + [QPP.Employer] + [QPP2.Employer] + [QPIP.Employer] + [HSF]" },
            Description = "The RL-1 slip of each employee paid Quebec source deductions in a year, and the RL-1 Summary: the slips' totals, the employer's QPP, QPP2 and QPIP and its health services fund contribution, what is owed, the remittances to Revenu Québec and the balance.",
        },
    ];

    /// <summary>
    /// What the forms a site got with version 3 lack: employment income before deductions, earnings within the year's
    /// maximums and the boxes pay codes report to.
    /// </summary>
    public static readonly IReadOnlyList<TaxFormUpgrade> Version4 =
    [
        new TaxFormUpgrade
        {
            Form = CanadaTaxForms.FormT4,
            Fields = ["20", "44", "46", "52", "30", "31", "32", "33", "34", "36", "40", "42", "66", "67", "71", "77", "85"],
            Formulas = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["14"] = "WAGES('IncomeTax')",
                ["26"] = "IF(HASTAX('CA-CPP', 'CA-QC-QPP'), LEAST(VALUE('MaximumPensionableEarnings'), GREATEST(WAGES('SocialInsurance'), IF(HASTAX('CA-QC-QPP'), TAXABLE('CA-QC-QPP'), TAXABLE('CA-CPP')))), 0)",
                ["56"] = "TAXABLE('CA-QC-QPIP')",
            },
            Values = ["MaximumParentalInsurableEarnings"],
            Checks = true,
            Description = "The T4 slip of each employee paid Canadian source deductions in a year, one for each province of employment, and the T4 Summary: the slips' totals, the employer's CPP and EI, the total deductions, the remittances to the CRA and the balance.",
        },
        new TaxFormUpgrade
        {
            Form = CanadaTaxForms.FormRl1,
            Fields = ["D", "F", "J", "K", "L", "M", "N", "P", "S", "T", "V", "W"],
            Formulas = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["A"] = "WAGES('IncomeTax')",
                ["G"] = "TAXABLE('CA-QC-QPP')",
                ["I"] = "TAXABLE('CA-QC-QPIP')",
            },
            Values = ["MaximumPensionableEarnings", "MaximumParentalInsurableEarnings"],
        },
    ];

    public CanadaTaxFormsMigrations(TaxFormRecipeSeeder seeder)
    {
        _seeder = seeder;
    }

    public async Task<int> CreateAsync()
    {
        await _seeder.SeedAsync(typeof(UnitedStatesTaxFormsMigrations).Assembly.GetName().Name, RecipeFileName);

        return 4;
    }

    // The maximums of the T4 are marked as set each year.
    public async Task<int> UpdateFrom1Async()
    {
        await _seeder.UpgradeAsync(typeof(UnitedStatesTaxFormsMigrations).Assembly.GetName().Name, RecipeFileName, Version2);

        return 2;
    }

    // The RL-1 Summary gets Quebec's labour standards and training contributions.
    public async Task<int> UpdateFrom2Async()
    {
        await _seeder.UpgradeAsync(typeof(UnitedStatesTaxFormsMigrations).Assembly.GetName().Name, RecipeFileName, Version3);

        return 3;
    }

    // The slips report employment income before deductions, and take the boxes pay codes report to.
    public async Task<int> UpdateFrom3Async()
    {
        await _seeder.UpgradeAsync(typeof(UnitedStatesTaxFormsMigrations).Assembly.GetName().Name, RecipeFileName, Version4);

        return 4;
    }
}

/// <summary>
/// Creates the table of records of employment.
/// </summary>
internal sealed class RecordsOfEmploymentMigrations : DataMigration
{
    public async Task<int> CreateAsync()
    {
        await RecordOfEmploymentIndexSchema.CreateAsync(SchemaBuilder);

        return 1;
    }
}
