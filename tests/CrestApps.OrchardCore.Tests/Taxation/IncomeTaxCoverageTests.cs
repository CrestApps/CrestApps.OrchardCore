using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Taxation;
using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Tests.Taxation;

/// <summary>
/// The taxes to expect as records of the site: added from their recipes, never over what the site changed, checked, and
/// asked for only on the days they are owed.
/// </summary>
public sealed class IncomeTaxCoverageTests
{
    private static readonly DateOnly _payDate = new(2027, 1, 15);

    [Theory]
    [InlineData("us", 264)]
    [InlineData("canada", 33)]
    public async Task TheRecipe_AddsEveryTaxOnce_AndKeepsWhatTheSiteChanged(string country, int count)
    {
        await using var harness = await CreateHarnessAsync();
        var shipped = ShippedTaxRules.ExpectedData(country);
        var code = shipped[0][nameof(IncomeTaxCoverage.TaxCode)].GetValue<string>();

        await harness.RunAsync(async services => Assert.Equal(count, await CatalogRecipeSeeder.SeedAsync(Manager(services), shipped, null)));
        await harness.RunAsync(async services =>
        {
            var tax = await Manager(services).FindByTaxCodeAsync(code, TestContext.Current.CancellationToken);

            tax.EffectiveTo = new DateOnly(2027, 6, 30);
            await Manager(services).UpdateAsync(tax, cancellationToken: TestContext.Current.CancellationToken);
        });
        await harness.RunAsync(async services => Assert.Equal(0, await CatalogRecipeSeeder.SeedAsync(Manager(services), shipped, null)));
        await harness.RunAsync(async services =>
        {
            Assert.Equal(count, (await Manager(services).ListAsync(TestContext.Current.CancellationToken)).Count);
            Assert.Equal(new DateOnly(2027, 6, 30), (await Manager(services).FindByTaxCodeAsync(code, TestContext.Current.CancellationToken)).EffectiveTo);
        });
    }

    [Theory]
    [InlineData("US-GA-NEW", "US-GA", null, null, null, true)]
    [InlineData("us-ga-sit", "US-GA", null, null, null, false)]
    [InlineData(null, "US-GA", null, null, null, false)]
    [InlineData("US-GA-NEW", "Georgia", null, null, null, false)]
    [InlineData("US-GA-NEW", "US-GA-ATLANTA", "the state", null, null, false)]
    [InlineData("US-GA-NEW", "US-GA", null, "2027-02-01", "2027-01-31", false)]
    public async Task ATax_IsChecked(string code, string jurisdiction, string collectedBy, string from, string to, bool valid)
    {
        await using var harness = await CreateHarnessAsync();

        await harness.RunAsync(services => Manager(services).CreateAsync(new IncomeTaxCoverage { TaxCode = "US-GA-SIT", Jurisdiction = "US-GA" }, TestContext.Current.CancellationToken).AsTask());
        await harness.RunAsync(async services => Assert.Equal(valid, (await Manager(services).ValidateAsync(new IncomeTaxCoverage
        {
            TaxCode = code,
            Jurisdiction = jurisdiction,
            CollectedBy = collectedBy,
            EffectiveFrom = Date(from),
            EffectiveTo = Date(to),
        }, TestContext.Current.CancellationToken)).Succeeded));
    }

    [Theory]
    [InlineData("2027-01-15", null, true)]
    [InlineData("2027-01-16", null, false)]
    [InlineData(null, "2027-01-15", true)]
    [InlineData(null, "2027-01-14", false)]
    public async Task ATax_IsAskedForFromItsFirstDayToItsLast(string from, string to, bool expected)
    {
        var site = new ShippedTaxRules
        {
            Expected = [new IncomeTaxCoverage { Jurisdiction = "US", TaxCode = "US-NEW", EffectiveFrom = Date(from), EffectiveTo = Date(to) }],
        };

        Assert.Equal(expected, (await ProblemsAsync(site)).Any(problem => problem.Code == IncomeTaxProblemCodes.NoRuleForJurisdiction && problem.TaxCode == "US-NEW"));
    }

    [Fact]
    public async Task WithNoTaxToExpectInACountry_ThePayIsStopped()
    {
        // Canada's list doesn't stand for the one of the United States.
        var site = new ShippedTaxRules { Expected = [.. ShippedTaxRules.ShippedExpected().Where(tax => tax.Jurisdiction.StartsWith("CA", StringComparison.Ordinal))] };
        var problem = Assert.Single(await ProblemsAsync(site));

        Assert.Equal(IncomeTaxProblemCodes.NoExpectedTaxes, problem.Code);
        Assert.Equal("US", problem.Jurisdiction);
    }

    private static async Task<IReadOnlyList<IncomeTaxProblem>> ProblemsAsync(ShippedTaxRules site)
        => [.. (await site.Provider().CalculateAsync(new IncomeTaxRequest
        {
            PayDate = _payDate,
            PeriodsPerYear = 26,
            RegisteredJurisdictions = ["US"],
            HomeJurisdictions = ["US"],
            WorkJurisdictions = ["US"],
            Income = { [IncomeTaxCategories.IncomeTax] = 1000m },
        }, TestContext.Current.CancellationToken)).Problems];

    private static DateOnly? Date(string value)
        => value is null ? null : DateOnly.Parse(value, System.Globalization.CultureInfo.InvariantCulture);

    private static IIncomeTaxCoverageManager Manager(IServiceProvider services)
        => services.GetRequiredService<IIncomeTaxCoverageManager>();

    private static Task<CalendarTestHarness> CreateHarnessAsync()
        => CalendarTestHarness.CreateAsync(
            services =>
            {
                services.AddIncomeTaxCore();
                services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<IncomeTaxCoverage>, IncomeTaxCoverageHandler>());
            },
            IncomeTaxCoverageIndexSchema.CreateAsync,
            [new IncomeTaxCoverageIndexProvider()],
            [TaxationConstants.IncomeTaxCollectionName]);
}
