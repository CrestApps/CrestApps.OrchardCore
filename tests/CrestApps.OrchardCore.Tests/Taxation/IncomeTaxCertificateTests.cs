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
/// The withholding certificates as records of the site: added from their recipes, never over what the site changed, checked,
/// and read by day.
/// </summary>
public sealed class IncomeTaxCertificateTests
{
    [Theory]
    [InlineData("us", 49, "US-GA")]
    [InlineData("canada", 3, "CA-QC")]
    public async Task TheRecipe_AddsEveryCertificateOnce_AndKeepsWhatTheSiteChanged(string country, int count, string jurisdiction)
    {
        await using var harness = await CreateHarnessAsync();
        var shipped = ShippedTaxRules.CertificateData(country);

        await harness.RunAsync(async services => Assert.Equal(count, await CatalogRecipeSeeder.SeedAsync(Manager(services), shipped, null)));
        await harness.RunAsync(async services =>
        {
            var certificate = (await Manager(services).ListAsync(TestContext.Current.CancellationToken)).Single(candidate => candidate.Jurisdiction == jurisdiction);

            certificate.Fields[0].Label = "Our words";
            await Manager(services).UpdateAsync(certificate, cancellationToken: TestContext.Current.CancellationToken);
        });
        await harness.RunAsync(async services => Assert.Equal(0, await CatalogRecipeSeeder.SeedAsync(Manager(services), shipped, null)));
        await harness.RunAsync(async services =>
        {
            var set = (await Manager(services).GetElectionsAsync(new DateOnly(2027, 1, 15), TestContext.Current.CancellationToken)).For(jurisdiction);

            Assert.Equal(jurisdiction, set.Jurisdiction);
            Assert.Equal("Our words", set.Fields[0].Label.Value);
        });
    }

    [Fact]
    public async Task AStateWithNoCertificateOfItsOwn_HasTheGeneralOne_AndACountryWithNoneTheFieldsOfAny()
    {
        await using var harness = await CreateHarnessAsync();

        await harness.RunAsync(async services => await CatalogRecipeSeeder.SeedAsync(Manager(services), ShippedTaxRules.CertificateData("us"), null));
        await harness.RunAsync(async services =>
        {
            var elections = await Manager(services).GetElectionsAsync(new DateOnly(2027, 1, 15), TestContext.Current.CancellationToken);

            Assert.Equal("US", elections.For("US").Jurisdiction);
            Assert.Equal((2, 15), elections.For("US").ExemptionEnds);
            Assert.Equal("US-*", elections.For("US-TX").Jurisdiction);
            Assert.Equal("*", elections.For("DE").Jurisdiction);
        });
    }

    [Fact]
    public async Task AFormThatReplacesAnother_IsUsedFromItsFirstDay()
    {
        await using var harness = await CreateHarnessAsync();
        var old = Certificate("US-GA", "Old form");
        var next = Certificate("US-GA", "New form");

        old.EffectiveTo = new DateOnly(2027, 6, 30);
        next.EffectiveFrom = new DateOnly(2027, 7, 1);

        await harness.RunAsync(async services =>
        {
            await Manager(services).CreateAsync(old, TestContext.Current.CancellationToken);
            await Manager(services).CreateAsync(next, TestContext.Current.CancellationToken);
        });
        await harness.RunAsync(async services =>
        {
            Assert.Equal("Old form", (await Manager(services).GetElectionsAsync(new DateOnly(2027, 6, 30), TestContext.Current.CancellationToken)).For("US-GA").DisplayName.Value);
            Assert.Equal("New form", (await Manager(services).GetElectionsAsync(new DateOnly(2027, 7, 1), TestContext.Current.CancellationToken)).For("US-GA").DisplayName.Value);
        });
    }

    [Theory]
    [InlineData("valid", true)]
    [InlineData("no name", false)]
    [InlineData("jurisdiction", false)]
    [InlineData("same jurisdiction", false)]
    [InlineData("no label", false)]
    [InlineData("same line twice", false)]
    [InlineData("no choices", false)]
    [InlineData("month without a day", false)]
    [InlineData("February 29", false)]
    public async Task ACertificate_IsChecked(string what, bool valid)
    {
        await using var harness = await CreateHarnessAsync();
        var certificate = Certificate("US-AL", "Form A-4");

        switch (what)
        {
            case "no name": certificate.Name = " "; break;
            case "jurisdiction": certificate.Jurisdiction = "Alabama"; break;
            case "same jurisdiction": certificate.Jurisdiction = "us-ga"; break;
            case "no label": certificate.Fields[0].Label = null; break;
            case "same line twice": certificate.Fields.Add(new IncomeTaxCertificateField { Name = "Allowances", Label = "Again", Kind = ElectionFieldKind.Integer }); break;
            case "no choices": certificate.Fields[0].Kind = ElectionFieldKind.Choice; break;
            case "month without a day": certificate.ExemptionEndsMonth = 2; break;
            case "February 29": (certificate.ExemptionEndsMonth, certificate.ExemptionEndsDay) = (2, 29); break;
        }

        await harness.RunAsync(services => Manager(services).CreateAsync(Certificate("US-GA", "Form G-4"), TestContext.Current.CancellationToken).AsTask());
        await harness.RunAsync(async services => Assert.Equal(valid, (await Manager(services).ValidateAsync(certificate, TestContext.Current.CancellationToken)).Succeeded));
    }

    private static IncomeTaxCertificate Certificate(string jurisdiction, string name)
        => new() { Jurisdiction = jurisdiction, Name = name, Fields = [new IncomeTaxCertificateField { Name = "Allowances", Label = "Allowances", Kind = ElectionFieldKind.Integer }] };

    private static IIncomeTaxCertificateManager Manager(IServiceProvider services)
        => services.GetRequiredService<IIncomeTaxCertificateManager>();

    private static Task<CalendarTestHarness> CreateHarnessAsync()
        => CalendarTestHarness.CreateAsync(
            services =>
            {
                services.AddIncomeTaxCore();
                services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<IncomeTaxCertificate>, IncomeTaxCertificateHandler>());
            },
            IncomeTaxCertificateIndexSchema.CreateAsync,
            [new IncomeTaxCertificateIndexProvider()],
            [TaxationConstants.IncomeTaxCollectionName]);
}
