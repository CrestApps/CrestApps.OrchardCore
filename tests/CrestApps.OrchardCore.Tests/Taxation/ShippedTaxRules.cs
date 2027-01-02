using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Taxation;
using CrestApps.OrchardCore.Taxation.Core;
using CrestApps.OrchardCore.Taxation.Core.Canada;
using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.Core.UnitedStates;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;

namespace CrestApps.OrchardCore.Tests.Taxation;

/// <summary>
/// The rules and tables of the shipped income tax recipes, and the built-in provider over them with every country pack
/// on. Tests take their figures from here, never from a copy.
/// </summary>
internal sealed class ShippedTaxRules
{
    private static readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    /// <summary>Gets the rules.</summary>
    public List<IncomeTaxRule> Rules { get; } = [];

    /// <summary>Gets the tables.</summary>
    public List<TaxTable> Tables { get; } = [];

    /// <summary>Gets or sets the taxes the site is expected to have rules for: the shipped ones.</summary>
    public IReadOnlyList<IncomeTaxCoverage> Expected { get; set; } = ShippedExpected();

    /// <summary>
    /// Reads shipped recipes by the end of their file name, such as united-states-2026.
    /// </summary>
    /// <param name="names">The names.</param>
    /// <returns>The rules and tables of all of them.</returns>
    public static ShippedTaxRules Read(params string[] names)
    {
        var shipped = new ShippedTaxRules();

        foreach (var name in names)
        {
            var recipe = JsonNode.Parse(File.ReadAllText(Path.Combine(Directory(), $"income-tax-{name}.recipe.json")))!.AsObject();

            foreach (var step in recipe["steps"]!.AsArray())
            {
                switch (step!["name"]!.GetValue<string>())
                {
                    case "TaxTable":
                        shipped.Tables.AddRange(step["TaxTables"].Deserialize<List<TaxTable>>(_options));
                        break;
                    case TaxationConstants.IncomeTaxRulesRecipeStepName:
                        shipped.Rules.AddRange(step[nameof(Rules)].Deserialize<List<IncomeTaxRule>>(_options));
                        break;
                }
            }
        }

        return shipped;
    }

    /// <summary>
    /// Gets the names of the shipped recipes, as <see cref="Read"/> takes them.
    /// </summary>
    /// <returns>The names.</returns>
    public static IEnumerable<string> Names()
        => System.IO.Directory.GetFiles(Directory(), "income-tax-*.recipe.json")
            .Select(path => Path.GetFileName(path)["income-tax-".Length..^".recipe.json".Length])
            .Order(StringComparer.Ordinal);

    /// <summary>
    /// Reads the shipped agreements between states, as the recipe writes them.
    /// </summary>
    /// <returns>The agreements.</returns>
    public static IReadOnlyList<JsonObject> AgreementData()
        => [.. CatalogRecipeSeeder.Entries(JsonNode.Parse(File.ReadAllText(Path.Combine(Directory(), "payroll-tax-reciprocity-us.recipe.json"))), TaxationConstants.IncomeTaxReciprocityRecipeStepName, "Agreements")];

    /// <summary>
    /// Reads the shipped agreements between states.
    /// </summary>
    /// <returns>The agreements.</returns>
    public static IReadOnlyList<IncomeTaxReciprocity> Agreements()
        => [.. AgreementData().Select(data => data.Deserialize<IncomeTaxReciprocity>(_options))];

    /// <summary>
    /// Reads the shipped taxes to expect, as the recipe writes them.
    /// </summary>
    /// <param name="country">The end of the recipe's file name, us or canada.</param>
    /// <returns>The taxes.</returns>
    public static IReadOnlyList<JsonObject> ExpectedData(string country)
        => [.. CatalogRecipeSeeder.Entries(JsonNode.Parse(File.ReadAllText(Path.Combine(Directory(), $"payroll-tax-expected-{country}.recipe.json"))), TaxationConstants.IncomeTaxCoverageRecipeStepName, "Taxes")];

    /// <summary>
    /// Reads the shipped taxes to expect in every country.
    /// </summary>
    /// <returns>The taxes.</returns>
    public static IReadOnlyList<IncomeTaxCoverage> ShippedExpected()
        => [.. ExpectedData("us").Concat(ExpectedData("canada")).Select(data => data.Deserialize<IncomeTaxCoverage>(_options))];

    /// <summary>
    /// Reads the shipped withholding certificates, as the recipe writes them.
    /// </summary>
    /// <param name="country">The end of the recipe's file name, us or canada.</param>
    /// <returns>The certificates.</returns>
    public static IReadOnlyList<JsonObject> CertificateData(string country)
        => [.. CatalogRecipeSeeder.Entries(JsonNode.Parse(File.ReadAllText(Path.Combine(Directory(), $"payroll-tax-certificates-{country}.recipe.json"))), TaxationConstants.IncomeTaxCertificateRecipeStepName, "Certificates")];

    /// <summary>
    /// Reads the shipped withholding certificate of a jurisdiction.
    /// </summary>
    /// <param name="jurisdiction">The jurisdiction, such as US or US-*.</param>
    /// <returns>The certificate's fields.</returns>
    public static ElectionFieldSet Certificate(string jurisdiction)
        => Certificates().Single(certificate => certificate.Jurisdiction == jurisdiction).ToFieldSet();

    /// <summary>
    /// Gets the election fields of a site with every country pack on.
    /// </summary>
    /// <returns>The field sets.</returns>
    public static IncomeTaxElectionOptions Elections()
    {
        var registered = new IncomeTaxElectionOptions();

        registered.FieldSets.Add(GenericElectionFields.Create());

        return IncomeTaxCertificateManager.Merge(registered, Certificates(), new DateOnly(2027, 1, 1));
    }

    private static IEnumerable<IncomeTaxCertificate> Certificates()
        => CertificateData("us").Concat(CertificateData("canada")).Select(data => data.Deserialize<IncomeTaxCertificate>(_options));

    /// <summary>
    /// Gets the repository's root folder.
    /// </summary>
    /// <returns>The folder.</returns>
    public static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "CrestApps.OrchardCore.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
    }

    /// <summary>
    /// Builds the built-in provider over these rules, as a site with every country pack on has it.
    /// </summary>
    /// <returns>The provider.</returns>
    public IIncomeTaxProvider Provider()
    {
        var manager = new Mock<IIncomeTaxRuleManager>();
        var tables = new InMemoryNamedCatalog<TaxTable>();

        manager.Setup(candidate => candidate.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync(Rules);

        foreach (var table in Tables)
        {
            tables.CreateAsync(table).AsTask().GetAwaiter().GetResult();
        }

        var services = new ServiceCollection();

        services.AddLogging();
        services.AddOptions();
        services.AddLocalization();
        services.AddIncomeTaxCore();
        services.AddIncomeTaxWithholdingMethod<UnitedStatesFormW4WithholdingMethod>();
        services.AddIncomeTaxWithholdingMethod<UnitedStatesStateCertificateWithholdingMethod>();
        services.AddUnitedStatesStateIncomeTax();
        services.AddIncomeTaxCountry(UnitedStatesIncomeTax.Jurisdiction);
        services.AddCanadaIncomeTax();
        services.AddScoped(_ => manager.Object);
        services.AddScoped(_ => Mock.Of<IIncomeTaxReciprocityManager>(candidate => candidate.ListAsync(It.IsAny<CancellationToken>()) == Task.FromResult(Agreements())));
        services.AddScoped(_ => Mock.Of<IIncomeTaxCertificateManager>(candidate => candidate.GetElectionsAsync(It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()) == Task.FromResult(Elections())));
        services.AddScoped(_ => Mock.Of<IIncomeTaxCoverageManager>(candidate => candidate.ListAsync(It.IsAny<CancellationToken>()) == Task.FromResult(Expected)));
        services.AddSingleton<INamedCatalog<TaxTable>>(tables);

        return services.BuildServiceProvider().CreateScope().ServiceProvider.GetServices<IIncomeTaxProvider>().Single();
    }

    private static string Directory()
        => Path.Combine(Root(), "src", "Modules", "CrestApps.OrchardCore.Taxation", "Recipes");
}
