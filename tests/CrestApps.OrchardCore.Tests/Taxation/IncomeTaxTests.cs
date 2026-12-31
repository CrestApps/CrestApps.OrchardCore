using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Resources;
using CrestApps.OrchardCore.Taxation;
using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.Core.UnitedStates;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules.Manifest;

namespace CrestApps.OrchardCore.Tests.Taxation;

/// <summary>
/// Income tax belongs to Taxation: the income tax rules, the provider seam, withholding methods, tax categories and
/// Form W-4 live in Taxation's assemblies, never see a Payroll type, and work from a neutral request.
/// </summary>
public sealed class IncomeTaxTests
{
    private static readonly Assembly[] _taxationAssemblies =
    [
        typeof(TaxationConstants).Assembly,
        typeof(IncomeTaxRulesProvider).Assembly,
        typeof(global::CrestApps.OrchardCore.Taxation.Startup).Assembly,
    ];

    [Fact]
    public void TaxationAssemblies_NeverReferenceAPayrollAssembly()
    {
        foreach (var assembly in _taxationAssemblies)
        {
            var payroll = assembly.GetReferencedAssemblies()
                .Where(reference => reference.Name.StartsWith("CrestApps.OrchardCore.Payroll", StringComparison.Ordinal))
                .Select(reference => reference.Name);

            Assert.Empty(payroll);
        }
    }

    [Fact]
    public void IncomeTaxTypes_LiveInTaxation()
    {
        Type[] types =
        [
            typeof(IncomeTaxRule),
            typeof(IncomeTaxCategories),
            typeof(IIncomeTaxProvider),
            typeof(IncomeTaxRequest),
            typeof(IncomeTaxResult),
            typeof(IncomeTaxLine),
            typeof(IIncomeTaxWithholdingMethod),
            typeof(IIncomeTaxRuleManager),
            typeof(IncomeTaxCategoryOptions),
            typeof(IncomeTaxElectionOptions),
            typeof(ElectionFieldSet),
            typeof(IncomeTaxRulesProvider),
            typeof(UnitedStatesFormW4WithholdingMethod),
        ];

        Assert.All(types, type => Assert.Contains(type.Assembly, _taxationAssemblies));
    }

    [Fact]
    public void TaxationFeatures_SalesTaxKeepsItsId_IncomeTaxDependsOnResourcesAndTaxTablesOnly()
    {
        var features = Features(typeof(global::CrestApps.OrchardCore.Taxation.Startup).Assembly);

        Assert.Equal("Sales Tax", features[TaxationConstants.Feature.Taxation].Name);
        Assert.Equal("CrestApps.OrchardCore.Taxation", TaxationConstants.Feature.Taxation);
        Assert.Equal([ResourcesConstants.Feature.Area, TaxationConstants.Feature.Tables], features[TaxationConstants.Feature.IncomeTax].Dependencies);
        Assert.Equal("Finance", features[TaxationConstants.Feature.IncomeTax].Category);
        Assert.Equal("CrestApps.OrchardCore.Taxation.IncomeTax", TaxationConstants.Feature.IncomeTax);
        Assert.Equal("CrestApps.OrchardCore.Taxation.IncomeTax.UnitedStates", TaxationConstants.Feature.IncomeTaxUnitedStates);
        Assert.Contains(TaxationConstants.Feature.IncomeTax, features[TaxationConstants.Feature.IncomeTaxUnitedStates].Dependencies);
    }

    [Fact]
    public void PayrollFeatures_DependOnTaxationIncomeTax_AndKeepOnlyTheFilings()
    {
        var features = Features(typeof(global::CrestApps.OrchardCore.Payroll.PaySetupStartup).Assembly);

        Assert.Contains(TaxationConstants.Feature.IncomeTax, features[PayrollConstants.Features.Payroll].Dependencies);
        Assert.DoesNotContain(features.Keys, id => id == "CrestApps.OrchardCore.Payroll.TaxTables");

        var filings = features[PayrollConstants.Features.UnitedStates];

        Assert.Equal("United States Payroll Filings", filings.Name);
        Assert.Contains(PayrollConstants.Features.Payroll, filings.Dependencies);
        Assert.Contains(TaxationConstants.Feature.IncomeTaxUnitedStates, filings.Dependencies);
    }

    [Fact]
    public void IncomeTaxFeature_CreatesTheIncomeTaxCollection()
    {
        var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();

        new IncomeTaxStartup().ConfigureServices(services);

        using var provider = Microsoft.Extensions.DependencyInjection.ServiceCollectionContainerBuilderExtensions.BuildServiceProvider(services);

        // Without it, a site's first read of the rules fails: no IncomeTax_Document table.
        Assert.Contains(TaxationConstants.IncomeTaxCollectionName, Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<Microsoft.Extensions.Options.IOptions<global::OrchardCore.Data.StoreCollectionOptions>>(provider).Value.Collections);
    }

    [Fact]
    public async Task TheBuiltInProvider_WorksFromANeutralRequest()
    {
        var rules = new[]
        {
            new IncomeTaxRule { ItemId = "ss", TaxCode = "US-SS-EE", Name = "Social Security", Jurisdiction = "US", Category = IncomeTaxCategories.SocialInsurance, Method = "Percentage", Rate = 6.2m, WageBase = 184500, EffectiveFrom = new DateOnly(2026, 1, 1) },
            new IncomeTaxRule { ItemId = "er", TaxCode = "US-SS-ER", Name = "Social Security (employer)", Jurisdiction = "US", Category = IncomeTaxCategories.SocialInsurance, Payer = IncomeTaxPayer.Employer, Method = "Percentage", Rate = 6.2m, EffectiveFrom = new DateOnly(2026, 1, 1) },
            new IncomeTaxRule { ItemId = "ca", TaxCode = "US-CA-SDI", Name = "California SDI", Jurisdiction = "US-CA", Category = IncomeTaxCategories.SocialInsurance, Method = "Percentage", Rate = 1, EffectiveFrom = new DateOnly(2026, 1, 1) },
        };
        var manager = new Mock<IIncomeTaxRuleManager>();

        manager.Setup(candidate => candidate.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync(rules);

        var provider = new IncomeTaxRulesProvider(manager.Object, new DefaultTaxCalculationMethodProvider([new PercentageTaxCalculationMethod()]), new InMemoryNamedCatalog<TaxTable>(), [], new CrestApps.OrchardCore.Tests.Telephony.Doubles.PassThroughStringLocalizer<IncomeTaxRulesProvider>());
        var request = new IncomeTaxRequest
        {
            PayerId = "employer",
            RegisteredJurisdictions = ["US"],
            IncomeKind = IncomeKind.Employment,
            PayDate = new DateOnly(2026, 11, 20),
            PeriodsPerYear = 26,
            Income = new Dictionary<string, decimal> { [IncomeTaxCategories.SocialInsurance] = 1000 },
            TaxesToDate = new Dictionary<string, IncomeTaxToDate> { ["US-SS-EE"] = new() { YearTaxableIncome = 184000 } },
        };

        var result = await provider.CalculateAsync(request, TestContext.Current.CancellationToken);

        // 500 left under the wage base at 6.2%, the employer's share on all 1000, and nothing for a jurisdiction the
        // employer isn't registered in.
        Assert.Equal(
            [("US-SS-EE", IncomeTaxPayer.Employee, 500m, 31m), ("US-SS-ER", IncomeTaxPayer.Employer, 1000m, 62m)],
            result.Lines.Select(line => (line.TaxCode, line.Payer, line.TaxableIncome, line.Amount)));

        request.IncomeKind = IncomeKind.Contractor;

        Assert.Empty((await provider.CalculateAsync(request, TestContext.Current.CancellationToken)).Lines);
    }

    [Fact]
    public async Task ARuleOnThePayersOwnRate_TakesTheValueOfItsTaxCode_AndNeedsOne()
    {
        var unemployment = new IncomeTaxRule { ItemId = "sui", TaxCode = "US-TX-SUI", Name = "Texas unemployment", Jurisdiction = "US-TX", Category = IncomeTaxCategories.Unemployment, Payer = IncomeTaxPayer.Employer, Method = "Percentage", PayerValue = IncomeTaxPayerValueKinds.Rate, EffectiveFrom = new DateOnly(2026, 1, 1) };
        var provider = Provider(unemployment);
        var request = new IncomeTaxRequest
        {
            Registrations = [new IncomeTaxRegistration { Jurisdiction = "US-TX", AccountId = "99-999999-9" }],
            PayerValues = [new IncomeTaxPayerValue { TaxCode = "US-TX-SUI", Value = 2.7m }],
            HomeJurisdictions = ["US-TX"],
            IncomeKind = IncomeKind.Employment,
            PayDate = new DateOnly(2026, 11, 20),
            PeriodsPerYear = 26,
            Income = new Dictionary<string, decimal> { [IncomeTaxCategories.Unemployment] = 1000 },
        };

        // The registration alone makes the employer registered there, and its rate for the tax applies: 2.7% of 1000.
        var line = Assert.Single((await provider.CalculateAsync(request, TestContext.Current.CancellationToken)).Lines);

        Assert.Equal(27m, line.Amount);
        Assert.Null(unemployment.Rate);

        // No value for the tax and no rate on the rule: not worked out, and said so.
        request.PayerValues = [];

        var result = await provider.CalculateAsync(request, TestContext.Current.CancellationToken);

        Assert.Empty(result.Lines);
        Assert.Empty(result.Warnings);
        Assert.Equal((IncomeTaxProblemCodes.NoPayerValue, "US-TX-SUI"), Assert.Single(result.Problems) is { } problem ? (problem.Code, problem.TaxCode) : default);

        // A rate on the rule is the fallback.
        unemployment.Rate = 3.1m;

        Assert.Equal(31m, Assert.Single((await provider.CalculateAsync(request, TestContext.Current.CancellationToken)).Lines).Amount);
    }

    [Fact]
    public async Task TwoRatedTaxesOfOneAgencyAndCategory_EachTakeTheirOwnRate()
    {
        // Two employer-rated taxes the same agency collects on the same wages, such as unemployment insurance and a
        // separately rated assessment: one registration, one category. A registration's single rate used to feed both.
        static IncomeTaxRule Rated(string code, string name)
            => new() { ItemId = code, TaxCode = code, Name = name, Jurisdiction = "US-MI", Category = IncomeTaxCategories.Unemployment, Payer = IncomeTaxPayer.Employer, Method = "Percentage", PayerValue = IncomeTaxPayerValueKinds.Rate, EffectiveFrom = new DateOnly(2026, 1, 1) };

        var provider = Provider(Rated("US-MI-SUI", "Michigan unemployment"), Rated("US-MI-OA", "Michigan obligation assessment"));
        var request = new IncomeTaxRequest
        {
            Registrations = [new IncomeTaxRegistration { Jurisdiction = "US-MI", AccountId = "UI-1", Categories = [IncomeTaxCategories.Unemployment] }],
            PayerValues =
            [
                new IncomeTaxPayerValue { TaxCode = "US-MI-SUI", Value = 2.7m },
                new IncomeTaxPayerValue { TaxCode = "us-mi-oa", Value = 0.6m },
            ],
            HomeJurisdictions = ["US-MI"],
            IncomeKind = IncomeKind.Employment,
            PayDate = new DateOnly(2026, 11, 20),
            PeriodsPerYear = 26,
            Income = new Dictionary<string, decimal> { [IncomeTaxCategories.Unemployment] = 1000 },
        };

        var lines = (await provider.CalculateAsync(request, TestContext.Current.CancellationToken)).Lines;

        Assert.Equal(27m, Assert.Single(lines, line => line.TaxCode == "US-MI-SUI").Amount);
        Assert.Equal(6m, Assert.Single(lines, line => line.TaxCode == "US-MI-OA").Amount);
    }

    [Fact]
    public async Task AShareOfAnotherTax_TakesThePayersOwnMultiplier_ElseItsOwn()
    {
        var employee = new IncomeTaxRule { ItemId = "ei", TaxCode = "CA-EI", Name = "Employment Insurance", Jurisdiction = "CA", Category = IncomeTaxCategories.SocialInsurance, Payer = IncomeTaxPayer.Employee, Method = "Percentage", Rate = 1.63m, EffectiveFrom = new DateOnly(2026, 1, 1) };
        var employer = new IncomeTaxRule { ItemId = "ei-er", TaxCode = "CA-EI-ER", Name = "Employment Insurance (employer)", Jurisdiction = "CA", Category = IncomeTaxCategories.SocialInsurance, Payer = IncomeTaxPayer.Employer, Source = IncomeTaxRuleSources.ShareOfTax, Method = "Percentage", ShareOfTaxCode = "CA-EI", ShareMultiplier = 1.4m, PayerValue = IncomeTaxPayerValueKinds.Multiplier, EffectiveFrom = new DateOnly(2026, 1, 1) };
        var provider = Provider(employee, employer);
        var request = new IncomeTaxRequest
        {
            RegisteredJurisdictions = ["CA"],
            HomeJurisdictions = ["CA-ON"],
            IncomeKind = IncomeKind.Employment,
            PayDate = new DateOnly(2026, 3, 13),
            PeriodsPerYear = 26,
            Income = new Dictionary<string, decimal> { [IncomeTaxCategories.SocialInsurance] = 1000 },
        };

        // 1.63% of 1,000 is 16.30; the employer pays 1.4 times it, 22.82.
        Assert.Equal(22.82m, await ShareAsync());

        // A reduced rate for a qualified wage-loss plan: 1.2 times, 19.56.
        request.PayerValues = [new IncomeTaxPayerValue { TaxCode = "CA-EI-ER", Value = 1.2m }];

        Assert.Equal(19.56m, await ShareAsync());

        // A rule that doesn't take the payer's multiplier ignores it.
        employer.PayerValue = null;

        Assert.Equal(22.82m, await ShareAsync());

        async Task<decimal> ShareAsync()
            => Assert.Single((await provider.CalculateAsync(request, TestContext.Current.CancellationToken)).Lines, line => line.TaxCode == "CA-EI-ER").Amount;
    }

    [Fact]
    public void ARuleSavedWithRateFromRegistration_ReadsAsAPayerRate_AndIsWrittenWithPayerValue()
    {
        var stored = JsonSerializer.Deserialize<IncomeTaxRule>("""{"TaxCode":"US-TX-SUI","Method":"Percentage","RateFromRegistration":true,"Rate":2.7}""");

        Assert.Equal(IncomeTaxPayerValueKinds.Rate, stored.PayerValue);

        var written = JsonSerializer.Serialize(stored);

        Assert.Contains("""
            "PayerValue":"Rate"
            """, written, StringComparison.Ordinal);
        Assert.DoesNotContain("RateFromRegistration", written, StringComparison.Ordinal);

        // A rule that says which value it takes keeps it.
        Assert.Equal(IncomeTaxPayerValueKinds.Multiplier, JsonSerializer.Deserialize<IncomeTaxRule>("""{"PayerValue":"Multiplier","RateFromRegistration":true}""").PayerValue);
    }

    [Fact]
    public async Task ARecipeWithRateFromRegistration_ImportsAPayerRate()
    {
        var rule = new IncomeTaxRule();

        await Handler().InitializingAsync(new InitializingContext<IncomeTaxRule>(rule, new JsonObject
        {
            ["TaxCode"] = "CA-QC-HSF",
            ["Source"] = IncomeTaxRuleSources.FlatRate,
            ["Method"] = "Percentage",
            ["Rate"] = 1.65m,
            ["RateFromRegistration"] = true,
        }), TestContext.Current.CancellationToken);

        Assert.Equal(IncomeTaxPayerValueKinds.Rate, rule.PayerValue);
    }

    [Theory]
    [InlineData(IncomeTaxRuleSources.FlatRate, "Percentage", "rate", true)]
    [InlineData(IncomeTaxRuleSources.FlatRate, "Percentage", "Multiplier", false)]
    [InlineData(IncomeTaxRuleSources.ShareOfTax, "Percentage", "Multiplier", true)]
    [InlineData(IncomeTaxRuleSources.ShareOfTax, "Percentage", "Rate", false)]
    [InlineData(IncomeTaxRuleSources.FixedAmount, "FixedAmount", "Rate", false)]
    [InlineData(IncomeTaxRuleSources.FlatRate, "Percentage", "PerHour", false)]
    public async Task APayerValue_FitsTheAmountItReplaces(string source, string method, string kind, bool valid)
    {
        var isShare = source == IncomeTaxRuleSources.ShareOfTax;
        var rule = new IncomeTaxRule
        {
            Name = "Tax",
            TaxCode = "XX-TAX",
            Jurisdiction = "XX",
            Category = IncomeTaxCategories.Unemployment,
            Source = source,
            Method = method,
            Rate = method == "Percentage" && !isShare ? 1m : null,
            FixedAmount = method == "FixedAmount" ? 5m : null,
            ShareOfTaxCode = isShare ? "XX-OTHER" : null,
            ShareMultiplier = isShare ? 1.4m : null,
            PayerValue = kind,
            EffectiveFrom = new DateOnly(2026, 1, 1),
        };
        var context = new ValidatingContext<IncomeTaxRule>(rule);

        await Handler().ValidatingAsync(context, TestContext.Current.CancellationToken);

        Assert.Equal(valid, !context.Result.Errors.Any(error => error.MemberNames.Contains(nameof(IncomeTaxRule.PayerValue))));
    }

    private static IncomeTaxRuleHandler Handler()
        => new(
            new TestClock(new DateTime(2026, 1, 5, 10, 0, 0, DateTimeKind.Utc)),
            new ServiceCollection()
                .AddSingleton<ITaxCalculationMethodProvider>(new DefaultTaxCalculationMethodProvider([new PercentageTaxCalculationMethod(), new FixedAmountTaxCalculationMethod()]))
                .BuildServiceProvider(),
            new PassThroughStringLocalizer<IncomeTaxRuleHandler>());

    private static IncomeTaxRulesProvider Provider(params IncomeTaxRule[] rules)
    {
        var manager = new Mock<IIncomeTaxRuleManager>();

        manager.Setup(candidate => candidate.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync(rules);

        return new IncomeTaxRulesProvider(manager.Object, new DefaultTaxCalculationMethodProvider([new PercentageTaxCalculationMethod()]), new InMemoryNamedCatalog<TaxTable>(), [], new PassThroughStringLocalizer<IncomeTaxRulesProvider>());
    }

    private static Dictionary<string, FeatureAttribute> Features(Assembly assembly)
        => assembly.GetCustomAttributes<FeatureAttribute>().Where(feature => feature.GetType() == typeof(FeatureAttribute)).ToDictionary(feature => feature.Id, StringComparer.Ordinal);
}
