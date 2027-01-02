using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Calculation;
using CrestApps.OrchardCore.Payroll.Core.Canada;
using CrestApps.OrchardCore.Payroll.Drivers;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Payroll.ViewModels;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Tests.Taxation;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// The payroll taxes only employers pay to a province. The rates and amounts here are round numbers made up for the
/// arithmetic: the recipe ships none, and no province's figure is claimed.
/// </summary>
public sealed class CanadaLeviesTests
{
    private const string Recipe = "payroll-canada-employer-levies.recipe.json";

    [Fact]
    public void TheRecipe_HasARuleForEachLevy_AndNoFigure()
    {
        var rules = Rules();

        Assert.Equal(CanadaLevies.TaxCodes(ShippedTaxAgencies.List(ShippedTaxAgencies.Canada)).Order(StringComparer.Ordinal), rules.Select(rule => rule.TaxCode).Order(StringComparer.Ordinal));
        Assert.All(rules, rule =>
        {
            Assert.Equal((IncomeTaxPayer.Employer, IncomeTaxPayerValueKinds.Rate, true), (rule.Payer, rule.PayerValue, rule.ByPlaceOfWork));
            Assert.Equal((null, null, null, null, null), (rule.Rate, rule.WageBase, rule.WageThreshold, rule.YearlyExemption, rule.YearlyMaximum));
            Assert.Empty(rule.Parameters);
        });
        Assert.All(PayrollTaxFormRecipes.Forms(Recipe), form => Assert.Empty(form["Values"]!.AsArray()));
    }

    [Theory]
    [InlineData(2, 0, null, 0, 2)]
    [InlineData(2, 400_000, 1_000_000d, 0, 1.2)]
    [InlineData(1, 0, 1_000_000d, 4_000, 0.6)]
    [InlineData(2, 400_000, 300_000d, 0, 0)]
    [InlineData(1, 0, 1_000_000d, 50_000, 0)]
    public void TheAccrualRate_SpreadsTheExemptionAndTheCreditOverTheEstimatedPayroll(double rate, double exemption, double? estimate, double credit, double expected)
    {
        var levy = Levy(ShippedTaxAgencies.Ontario, 2026, (decimal)rate, (decimal)exemption, (decimal?)estimate, (decimal)credit);

        Assert.Equal((decimal)expected, CanadaLevies.AccrualRate(levy), 6);
    }

    [Theory]
    [InlineData(1_200_000, 16_000)]
    [InlineData(400_000, 0)]
    [InlineData(100, 0)]
    public void TheYearOwes_TheRateAboveTheExemption(double payroll, double expected)
        => Assert.Equal((decimal)expected, CanadaLevies.Due(Levy(ShippedTaxAgencies.Ontario, 2026, 2m, 400_000m, 1_000_000m), (decimal)payroll));

    [Fact]
    public async Task APay_AccruesTheLevyOfTheProvinceItIsWorkedIn_AndStopsWithoutTheYearsFigures()
    {
        var employer = Employer(Levy(ShippedTaxAgencies.Ontario, 2026, 2m, 400_000m, 1_000_000m), Levy(ShippedTaxAgencies.BritishColumbia, 2026, 3m));

        var ontario = await PayAsync(employer, "CA-ON", new DateOnly(2026, 3, 13));
        var line = Assert.Single(ontario.Lines, IsLevy);

        Assert.Equal((ShippedTaxAgencies.Ontario, PayLinePayer.Employer, 5000m, 60m), (line.TaxCode, line.Payer, line.TaxableWages, line.Amount));
        Assert.Empty(ontario.Blockers);

        // A rate under Assigned rates comes first.
        employer.TaxValues.Add(new EmployerTaxValue { TaxCode = ShippedTaxAgencies.Ontario, Rates = [new DatedRate { EffectiveFrom = new DateOnly(2026, 1, 1), Rate = 1m }] });
        Assert.Equal(50m, Assert.Single((await PayAsync(employer, "CA-ON", new DateOnly(2026, 3, 13))).Lines, IsLevy).Amount);
        employer.TaxValues.Clear();

        // The figures are the year's: the next year's pay needs its own.
        var next = await PayAsync(employer, "CA-ON", new DateOnly(2027, 1, 8));

        Assert.DoesNotContain(next.Lines, IsLevy);
        Assert.Single(next.Blockers, blocker => blocker.Message.Contains(ShippedTaxAgencies.Ontario, StringComparison.Ordinal));

        // Not registered with the province: nothing.
        employer.Registrations = [new EmployerTaxRegistration { Jurisdiction = "CA" }];
        Assert.DoesNotContain((await PayAsync(employer, "CA-ON", new DateOnly(2026, 3, 13))).Lines, IsLevy);
    }

    [Fact]
    public void TheYearsForm_ComparesWhatIsDueWithWhatWasAccruedAndPaid()
    {
        var form = PayrollTaxFormRecipes.Form(Recipe, ShippedTaxAgencies.Ontario);
        var employer = Employer(Levy(ShippedTaxAgencies.Ontario, 2026, 2m, 4_000m, 10_000m));
        var filing = PayrollTaxFormRecipes.Prepare(form, [Statement(6_000m, 72m), Statement(6_000m, 72m)], new Dictionary<string, PayCode>(), 2026, employer: employer,
            deposits: [new TaxDeposit { Jurisdiction = "CA-ON", Group = TaxLiabilityGroups.Withholding, Amount = 100m, PeriodStart = new DateOnly(2026, 1, 1), PeriodEnd = new DateOnly(2026, 12, 31) }]);

        // 2% of 12,000 − 4,000 is 160; 144 was accrued on the estimate of 10,000.
        Assert.Equal((12_000m, 4_000m, 2m, 160m, 144m, 16m, 100m, 60m),
            (filing.Boxes["Payroll"], filing.Boxes["Exemption"], filing.Boxes["Rate"], filing.Boxes["Due"], filing.Boxes["Accrued"], filing.Boxes["Difference"], filing.Boxes["Paid"], filing.Boxes["Balance"]));
        Assert.Empty(filing.Notes);

        // Without the year's figures the form says so, and what was accrued is due.
        var without = PayrollTaxFormRecipes.Prepare(form, [Statement(6_000m, 72m)], new Dictionary<string, PayCode>(), 2026, employer: Employer());

        Assert.Equal(72m, without.Boxes["Due"]);
        Assert.Single(without.Notes);
    }

    [Fact]
    public void TheCard_ReadsTheRows_AndLeavesOutAnEmptyOne()
    {
        var driver = new EmployerCanadaDisplayDriver(null, new PassThroughStringLocalizer<EmployerCanadaDisplayDriver>());
        var levies = driver.ReadLevies(
        [
            new CanadaLevyRow { TaxCode = ShippedTaxAgencies.Ontario, Year = 2026, Rate = "1.5", Exemption = "1000", EstimatedPayroll = "5000.50" },
            new CanadaLevyRow(),
        ], null);

        var levy = Assert.Single(levies);

        Assert.Equal((ShippedTaxAgencies.Ontario, 2026, 1.5m, 1000m, 5000.5m, 0m), (levy.TaxCode, levy.Year, levy.Rate, levy.Exemption, levy.EstimatedPayroll, levy.Credit));
    }

    private static bool IsLevy(PayStatementLine line)
        => line.Type == PayLineType.Tax && line.TaxCode is ShippedTaxAgencies.Ontario or ShippedTaxAgencies.BritishColumbia;

    private static List<IncomeTaxRule> Rules()
        => [.. JsonNode.Parse(File.ReadAllText(Path.Combine(ShippedTaxRules.Root(), "src", "Modules", "CrestApps.OrchardCore.Payroll", "Recipes", Recipe)))!["steps"]!.AsArray()
            .Single(step => step!["name"]!.GetValue<string>() == "IncomeTaxRules")!["Rules"]!.AsArray()
            .Select(rule => rule.Deserialize<IncomeTaxRule>(CatalogDeploymentSerializer.Options))];

    private static CanadaLevy Levy(string code, int year, decimal rate, decimal exemption = 0, decimal? estimate = null, decimal credit = 0)
        => new() { TaxCode = code, Year = year, Rate = rate, Exemption = exemption, EstimatedPayroll = estimate, Credit = credit };

    private static Employer Employer(params CanadaLevy[] levies)
    {
        var employer = new Employer
        {
            ItemId = "employer",
            Name = "Maple Works",
            Currency = "CAD",
            Registrations = [new EmployerTaxRegistration { Jurisdiction = "CA" }, new EmployerTaxRegistration { Jurisdiction = "CA-ON" }, new EmployerTaxRegistration { Jurisdiction = "CA-BC" }],
        };

        employer.Put(new CanadaEmployerSettings { Levies = [.. levies] });

        return employer;
    }

    private static PayStatement Statement(decimal wages, decimal levy)
        => new()
        {
            ProfileId = "profile",
            StaffMemberId = "lee",
            PayDate = new DateOnly(2026, 6, 15),
            Lines = [new PayStatementLine { Type = PayLineType.Tax, TaxCode = ShippedTaxAgencies.Ontario, Jurisdiction = "CA-ON", TaxCategory = IncomeTaxCategories.SocialInsurance, Payer = PayLinePayer.Employer, TaxableWages = wages, SubjectWages = wages, Amount = levy }],
        };

    private static async Task<PayCalculationContext> PayAsync(Employer employer, string province, DateOnly payDate)
    {
        var categories = new IncomeTaxCategoryOptions();
        var services = new ServiceCollection().AddSingleton<IEmployerTaxValueProvider, CanadaLevyValues>().BuildServiceProvider();
        var shipped = ShippedTaxRules.Read("canada-2026");

        shipped.Rules.AddRange(Rules());

        var step = new TaxesPayCalculationStep([shipped.Provider()], Options.Create(categories), services, new PassThroughStringLocalizer<TaxesPayCalculationStep>());
        var code = new PayCode { ItemId = "regular", Code = "REG", Class = PayCodeClass.Earning, Kind = PayCodeKinds.Regular };
        var settings = PayrollPayCodeSettingsExtensions.DefaultsFor(code);

        settings.TaxTreatment[IncomeTaxCategories.IncomeTax] = PayCodeTaxTreatment.Taxed;
        settings.TaxTreatment[IncomeTaxCategories.SocialInsurance] = PayCodeTaxTreatment.Taxed;
        code.Put(settings);

        var context = new PayCalculationContext
        {
            Employer = employer,
            Profile = new EmployeePayProfile { StaffMemberId = "lee" },
            PayDate = payDate,
            WorkJurisdictions = ["CA", province],
            HomeJurisdictions = ["CA", province],
            Codes = new Dictionary<string, PayCode> { [code.ItemId] = code },
        };

        context.Lines.Add(new PayStatementLine { Type = PayLineType.Earning, PayCodeId = code.ItemId, Amount = 5000m });

        await step.ExecuteAsync(context, TestContext.Current.CancellationToken);

        return context;
    }
}
