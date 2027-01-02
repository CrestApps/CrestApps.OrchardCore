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
/// The agreements between states as records of the site: added from their recipe, never twice and never over what the site
/// changed, checked, and in use on the days they name.
/// </summary>
public sealed class IncomeTaxReciprocityTests
{
    [Fact]
    public async Task TheRecipe_AddsEveryAgreementOnce_AndKeepsWhatTheSiteChanged()
    {
        await using var harness = await CreateHarnessAsync();
        var shipped = ShippedTaxRules.AgreementData();

        Assert.Equal(60, shipped.Count);

        await harness.RunAsync(async services => Assert.Equal(60, await CatalogRecipeSeeder.SeedAsync(Manager(services), shipped, null)));
        await harness.RunAsync(async services =>
        {
            var agreement = (await Manager(services).ListAsync(TestContext.Current.CancellationToken)).Single(candidate => candidate.Covers("US-PA", "US-NJ", new DateOnly(2027, 1, 15)));

            agreement.EffectiveTo = new DateOnly(2027, 6, 30);
            await Manager(services).UpdateAsync(agreement, cancellationToken: TestContext.Current.CancellationToken);
        });
        await harness.RunAsync(async services => Assert.Equal(0, await CatalogRecipeSeeder.SeedAsync(Manager(services), shipped, null)));
        await harness.RunAsync(async services =>
        {
            var agreements = await Manager(services).ListAsync(TestContext.Current.CancellationToken);

            Assert.Equal(60, agreements.Count);
            Assert.Equal(new DateOnly(2027, 6, 30), Assert.Single(agreements, candidate => candidate.Home == "US-PA" && candidate.Work == "US-NJ").EffectiveTo);
        });
    }

    [Fact]
    public async Task AnAgreementTheSiteAlreadyAdded_IsNotAddedAgain()
    {
        await using var harness = await CreateHarnessAsync();

        await harness.RunAsync(services => Manager(services).CreateAsync(Agreement("US-PA", "US-NJ"), TestContext.Current.CancellationToken).AsTask());
        await harness.RunAsync(async services => Assert.Equal(59, await CatalogRecipeSeeder.SeedAsync(Manager(services), ShippedTaxRules.AgreementData(), null)));
    }

    [Theory]
    [InlineData("US-PA", "US-NJ", "2027-07-01", null, true)]
    [InlineData("US-PA", "US-NJ", "2027-06-30", null, false)]
    [InlineData("US-NJ", "US-PA", null, null, true)]
    [InlineData("US-NJ", "US-NJ", null, null, false)]
    [InlineData("Pennsylvania", "US-NY", null, null, false)]
    [InlineData("US-PA", null, null, null, false)]
    [InlineData("US-PA", "US-NY", "2027-02-01", "2027-01-31", false)]
    public async Task AnAgreement_IsChecked(string home, string work, string from, string to, bool valid)
    {
        await using var harness = await CreateHarnessAsync();
        var first = Agreement("US-PA", "US-NJ");

        first.EffectiveTo = new DateOnly(2027, 6, 30);

        await harness.RunAsync(services => Manager(services).CreateAsync(first, TestContext.Current.CancellationToken).AsTask());
        await harness.RunAsync(async services =>
        {
            var agreement = Agreement(home, work);

            agreement.EffectiveFrom = Date(from);
            agreement.EffectiveTo = Date(to);

            Assert.Equal(valid, (await Manager(services).ValidateAsync(agreement, TestContext.Current.CancellationToken)).Succeeded);
        });
    }

    [Theory]
    [InlineData("2027-02-28", false)]
    [InlineData("2027-03-01", true)]
    [InlineData("2027-06-30", true)]
    [InlineData("2027-07-01", false)]
    public void AnAgreement_CoversItsFirstAndItsLastDay(string payDate, bool covered)
    {
        var agreement = Agreement("US-PA", "US-NJ");

        agreement.EffectiveFrom = new DateOnly(2027, 3, 1);
        agreement.EffectiveTo = new DateOnly(2027, 6, 30);

        Assert.Equal(covered, agreement.Covers("US-PA", "US-NJ", Date(payDate).Value));
        Assert.False(agreement.Covers("US-NJ", "US-PA", Date(payDate).Value));
    }

    private static DateOnly? Date(string value)
        => value is null ? null : DateOnly.Parse(value, System.Globalization.CultureInfo.InvariantCulture);

    private static IncomeTaxReciprocity Agreement(string home, string work)
        => new() { Home = home, Work = work };

    private static IIncomeTaxReciprocityManager Manager(IServiceProvider services)
        => services.GetRequiredService<IIncomeTaxReciprocityManager>();

    private static Task<CalendarTestHarness> CreateHarnessAsync()
        => CalendarTestHarness.CreateAsync(
            services =>
            {
                services.AddIncomeTaxCore();
                services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<IncomeTaxReciprocity>, IncomeTaxReciprocityHandler>());
            },
            IncomeTaxReciprocityIndexSchema.CreateAsync,
            [new IncomeTaxReciprocityIndexProvider()],
            [TaxationConstants.IncomeTaxCollectionName]);
}
