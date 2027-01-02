using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Geo.Models;
using CrestApps.OrchardCore.Geo.Services;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.LocalTaxes;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Indexes;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Migrations;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Models;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Teams.Models;
using CrestApps.OrchardCore.Teams.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Taxation;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.LocalTaxes;

/// <summary>
/// The local tax codes suggested from an address: public buildings the Census Bureau found give the codes of the states'
/// own lists, a place that fits no entry gives none, and nothing changes until a person confirms.
/// </summary>
public sealed class LocalTaxSuggestionTests
{
    private const string Ohio = "US-OH";
    private const string Home = "LocalCode";
    private const string Work = "WorkLocalCode";

    private static readonly DateOnly _day = new(2027, 3, 1);

    // Maryland's withholding of 2027 isn't published yet.
    private static readonly string[] _sets = ["us-in-2027", "us-ky-2027", "us-md-2026", "us-ny-2027", "us-oh-2027", "us-pa-2027", "us-wv-2027", "us-co-2027"];
    private static readonly Lazy<List<IncomeTaxRule>> _rules = new(() => [.. _sets.SelectMany(Rules)]);
    private static readonly Lazy<List<LocalTaxCodeRule>> _codes = new(() => [.. CodeData().Select(data => data.Deserialize<LocalTaxCodeRule>(CatalogDeploymentSerializer.Options))]);
    private static readonly Lazy<JsonArray> _buildings = new(() => JsonNode.Parse(File.ReadAllText(Path.Combine(ShippedTaxRules.Root(), "tests", "fixtures", "tax", "census-areas.json")))["addresses"].AsArray());

    public static TheoryData<string> Buildings => [.. _buildings.Value.Select(building => (string)building["address"])];

    [Theory]
    [MemberData(nameof(Buildings))]
    public void APublicBuilding_GivesTheCodesOfTheStatesOwnList(string address)
    {
        // Arrange
        var building = _buildings.Value.First(item => (string)item["address"] == address);
        var state = (string)building["state"];
        var match = Match(building);

        // Act
        var suggestions = LocalTaxSuggestionService.Suggest(state, match, state, match, _rules.Value, _codes.Value);

        // Assert
        Assert.Equal((string)building["home"], suggestions.FirstOrDefault(suggestion => suggestion.Field == Home)?.Code, ignoreCase: true);
        Assert.Equal((string)building["work"], suggestions.FirstOrDefault(suggestion => suggestion.Field == Work)?.Code);
    }

    [Fact]
    public void SomeoneWhoLivesInAnotherState_GetsTheStatesCodeForThat()
    {
        var harrisburg = Match("501 N 3rd");
        var annapolis = Match("100 State");
        var indianapolis = Match("200 W Wash");

        Assert.Equal([("US-MD", Home, "NONRESIDENT")], Codes(LocalTaxSuggestionService.Suggest("US-VA", null, "US-MD", annapolis, _rules.Value, _codes.Value)));
        Assert.Equal([("US-PA", Home, "880000"), ("US-PA", Work, "220401")], Codes(LocalTaxSuggestionService.Suggest("US-NJ", null, "US-PA", harrisburg, _rules.Value, _codes.Value)));

        // Indiana takes the county of the work.
        Assert.Equal([("US-IN", Home, "49")], Codes(LocalTaxSuggestionService.Suggest("US-IL", null, "US-IN", indianapolis, _rules.Value, _codes.Value)));
    }

    [Fact]
    public void WorkOutsideAnyMunicipality_IsOhiosCodeForThat_AndAnUnknownOneHasNone()
    {
        var township = new AddressAreaMatch("x", [new(AddressAreaKind.County, "39049", "Franklin County"), new(AddressAreaKind.CountySubdivision, "3904900000", "Prairie township")]);
        var unknown = new AddressAreaMatch("x", [new(AddressAreaKind.County, "39049", "Franklin County"), new(AddressAreaKind.Municipality, "3999999", "Nowhere village")]);

        Assert.Equal("00000", Assert.Single(LocalTaxSuggestionService.Suggest("US-KY", null, Ohio, township, _rules.Value, _codes.Value)).Code);

        var suggestion = Assert.Single(LocalTaxSuggestionService.Suggest("US-KY", null, Ohio, unknown, _rules.Value, _codes.Value));

        Assert.Equal((null, LocalTaxOutcome.NotListed, "Nowhere village"), (suggestion.Code, suggestion.Outcome, suggestion.Place));
        Assert.Equal(LocalTaxOutcome.NoAddress, Assert.Single(LocalTaxSuggestionService.Suggest("US-KY", null, Ohio, null, _rules.Value, _codes.Value)).Outcome);
    }

    [Fact]
    public void ATownInTwoSchoolDistricts_GoesByTheDistrict_AndGetsNoCodeWithoutIt()
    {
        var jeannette = Match("101 N 2nd");
        var without = new AddressAreaMatch("x", [.. jeannette.Areas.Where(area => area.Kind != AddressAreaKind.SchoolDistrict)]);

        var pennsylvania = _codes.Value.Single(code => code.Jurisdiction == "US-PA").Places;

        Assert.Equal("650801", LocalTaxPlaces.Find(LocalTaxCodeSource.SubdivisionList, pennsylvania, jeannette));
        Assert.Null(LocalTaxPlaces.Find(LocalTaxCodeSource.SubdivisionList, pennsylvania, without));
    }

    [Fact]
    public void WithoutTheStatesRules_NothingIsSuggested()
        => Assert.Empty(LocalTaxSuggestionService.Suggest(Ohio, Match("65 E"), Ohio, Match("65 E"), [], _codes.Value));

    [Theory]
    [InlineData("527 W", "US-KY", "US-KY-LOUISVILLE")]
    [InlineData("200 E Main", "US-KY", "US-KY-LEXINGTON")]
    [InlineData("120 Broadway", "US-NY", "US-NY-NYC")]
    [InlineData("800 5th", "US-WV", "US-WV-HUNTINGTON")]
    [InlineData("1400 John", "US-PA", "US-PA-PHILADELPHIA")]
    [InlineData("6060 S", "US-CO", "US-CO-GREENWOODVILLAGE")]
    public void ACitysOwnRule_IsFoundByItsPlace(string address, string state, string jurisdiction)
    {
        Assert.Contains(_rules.Value, rule => rule.Jurisdiction == jurisdiction);
        Assert.Contains(jurisdiction, LocalTaxSuggestionService.JurisdictionsOf(state, Match(address), _codes.Value));
    }

    [Fact]
    public async Task TheLookup_UsesTheWorkSite_AndComparesWithTheCertificate()
    {
        // Arrange: a home in Columbus Grove and a work site in Columbus, whose code the certificate has.
        var profile = Profile();

        profile.WorkSiteTeamId = "site";
        profile.Elections = [Certificate((Work, "18000"))];

        var service = Service(new Team { ItemId = "site", Address = At("65 E State St", "Columbus") });

        // Act
        var lookup = await service.LookUpAsync(profile, _day, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([(Ohio, Home, "6901"), (Ohio, Work, "18000")], Codes(lookup.Suggestions));
        Assert.Equal([false, true], lookup.Suggestions.Select(suggestion => suggestion.IsCurrent));
        Assert.All(lookup.Suggestions, suggestion => Assert.True(suggestion.HasCertificate));
        Assert.True((await service.GetAddressesAsync(profile, _day, TestContext.Current.CancellationToken)).IsWorkSite);
    }

    [Fact]
    public async Task AnIndianaHome_IsTheOneOfJanuary1()
    {
        var profile = new EmployeePayProfile { HomeAddress = At("227 W Jefferson Blvd", "South Bend", "IN") };

        profile.MoveTo(At("200 W Washington St", "Indianapolis", "IN"), new DateOnly(2027, 2, 1));

        Assert.Equal("South Bend", (await Service().GetAddressesAsync(profile, _day, TestContext.Current.CancellationToken)).Home.City);
        Assert.Equal("Indianapolis", (await Service().GetAddressesAsync(profile, new DateOnly(2028, 1, 5), TestContext.Current.CancellationToken)).Home.City);
    }

    [Fact]
    public async Task AConfirmedCode_GoesOnACopyOfTheCertificate()
    {
        var profile = Profile();

        profile.Elections = [Certificate(("Allowances", "3"), (Work, "16000"))];

        var added = await Service().ApplyAsync(profile, [(Ohio, Work, "18000"), (Ohio, Home, "6901")], _day, "mike", DateTime.UnixEpoch, TestContext.Current.CancellationToken);
        var certificate = profile.ElectionOn(Ohio, _day);

        Assert.Equal(1, added);
        Assert.Equal(2, profile.Elections.Count);
        Assert.Equal(("3", "18000", "6901", "mike"), (certificate.Values["Allowances"], certificate.Values[Work], certificate.Values[Home], certificate.EnteredBy));
        Assert.Equal("16000", profile.Elections[0].Values[Work]);
    }

    [Theory]
    [InlineData(Ohio, Work, "99999")]
    [InlineData(Ohio, "Exempt", "true")]
    [InlineData("US-PA", Work, "220401")]
    public async Task ACodeTheRulesDontKnow_OrAStateWithoutACertificate_ChangesNothing(string state, string field, string code)
    {
        var profile = Profile();

        profile.Elections = [Certificate()];

        Assert.Equal(0, await Service().ApplyAsync(profile, [(Ohio, Work, "18000"), (state, field, code)], _day, "mike", DateTime.UnixEpoch, TestContext.Current.CancellationToken));
        Assert.Single(profile.Elections);
        Assert.Empty(profile.Elections[0].Values);
    }

    [Fact]
    public async Task TheRecipe_AddsAStateOnce_AndALineThatIsNoPlaceIsRefused()
    {
        await using var harness = await CalendarTestHarness.CreateAsync(services =>
        {
            services.AddScoped<LocalTaxCodeRuleStore>();
            services.AddScoped<ILocalTaxCodeRuleManager, LocalTaxCodeRuleManager>();
            services.AddScoped<ICatalogEntryHandler<LocalTaxCodeRule>, LocalTaxCodeRuleHandler>();
        }, LocalTaxCodeRuleIndexSchema.CreateAsync, [new LocalTaxCodeRuleIndexProvider()], [PayrollConstants.CollectionName]);

        Task<int> SeedAsync()
            => harness.RunAsync(services => CatalogRecipeSeeder.SeedAsync(services.GetRequiredService<ILocalTaxCodeRuleManager>(), CodeData(), null));

        Assert.Equal(6, await SeedAsync());
        Assert.Equal(0, await SeedAsync());

        await harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<ILocalTaxCodeRuleManager>();
            var found = await manager.FindForAsync(_day, TestContext.Current.CancellationToken);

            async Task<bool> AcceptsAsync(string json)
                => (await manager.ValidateAsync(await manager.NewAsync(JsonNode.Parse(json)))).Succeeded;

            Assert.Equal(CodeData().Select(data => data["ItemId"]!.GetValue<string>()).Order(StringComparer.Ordinal), found.Select(rule => rule.ItemId).Order(StringComparer.Ordinal));
            Assert.Equal(2945, found.Sum(rule => rule.Places.Count));
            Assert.Equal("US-NY-NYC", found.Single(rule => rule.Jurisdiction == "US-NY").CityOfCounty["36061"]);
            Assert.False(await AcceptsAsync("""{ "Jurisdiction": "US-OH", "Work": "MunicipalityFips" }"""));
            Assert.False(await AcceptsAsync("""{ "Jurisdiction": "US-DE", "Home": "CountyList" }"""));
            Assert.False(await AcceptsAsync("""{ "Jurisdiction": "US-DE", "Home": "CountyList", "Places": ["01 Kent"] }"""));
            Assert.False(await AcceptsAsync("""{ "Jurisdiction": "US-DE", "CityOfCounty": { "10003": null } }"""));
            Assert.True(await AcceptsAsync("""{ "Jurisdiction": "US-DE", "Home": "CountyList", "Places": ["01|Kent||"] }"""));
        });
    }

    private static IEnumerable<JsonObject> CodeData()
        => CatalogRecipeSeeder.Entries(
            JsonNode.Parse(File.ReadAllText(Path.Combine(ShippedTaxRules.Root(), "src", "Modules", "CrestApps.OrchardCore.Payroll.LocalTaxes", "Recipes", LocalTaxCodeRuleMigrations.RecipeFileName))),
            LocalTaxesConstants.CodeRulesRecipeStepName,
            "Rules");

    private static EmployeePayProfile Profile()
        => new() { ItemId = "p", EmployerId = "e", HomeAddress = At("201 S Main St", "Columbus Grove") };

    private static Address At(string street, string city, string region = "OH")
        => new() { Country = "US", AddressLine1 = street, City = city, Region = region };

    private static TaxElection Certificate(params (string Name, string Value)[] values)
        => new() { Jurisdiction = Ohio, EffectiveFrom = new DateOnly(2026, 1, 1), Values = values.ToDictionary(value => value.Name, value => value.Value, StringComparer.Ordinal) };

    private static LocalTaxSuggestionService Service(Team site = null)
    {
        var areas = new Mock<IAddressAreaProvider>();
        var rules = new Mock<IIncomeTaxRuleManager>();
        var teams = new Mock<ITeamManager>();
        var homes = new Mock<IPayrollHomeJurisdictionResolver>();
        var codes = new Mock<ILocalTaxCodeRuleManager>();

        areas.Setup(value => value.FindAsync(It.IsAny<Address>(), It.IsAny<CancellationToken>())).ReturnsAsync((Address address, CancellationToken _) => [Match(address.AddressLine1)]);
        rules.Setup(value => value.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync(_rules.Value);
        codes.Setup(value => value.FindForAsync(It.IsAny<DateOnly>(), It.IsAny<CancellationToken>())).ReturnsAsync(_codes.Value);
        teams.Setup(value => value.FindByIdAsync("site", It.IsAny<CancellationToken>())).ReturnsAsync(site);
        homes.Setup(value => value.ResolveAsync(It.IsAny<EmployeePayProfile>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);

        return new LocalTaxSuggestionService(areas.Object, rules.Object, codes.Object, Mock.Of<IEmployerManager>(), [teams.Object], [new PayrollTeamsFeature()], homes.Object);
    }

    private static IEnumerable<(string, string, string)> Codes(IEnumerable<LocalTaxSuggestion> suggestions)
        => suggestions.Select(suggestion => (suggestion.Jurisdiction, suggestion.Field, suggestion.Code));

    private static AddressAreaMatch Match(string address)
        => Match(_buildings.Value.First(building => ((string)building["address"]).StartsWith(address, StringComparison.Ordinal)));

    private static AddressAreaMatch Match(JsonNode building)
        => new((string)building["address"], [.. building["areas"].AsArray().Select(area => new AddressArea(Enum.Parse<AddressAreaKind>((string)area["kind"]), (string)area["code"], (string)area["name"]))]);

    private static IEnumerable<IncomeTaxRule> Rules(string state)
        => JsonNode.Parse(File.ReadAllText(Path.Combine(ShippedTaxRules.Root(), "src", "Modules", "CrestApps.OrchardCore.Taxation", "Recipes", $"income-tax-{state}.recipe.json")))["steps"].AsArray()
            .SelectMany(step => step["Rules"] as JsonArray ?? [])
            .Select(rule => rule.Deserialize<IncomeTaxRule>(JOptions.Default));
}
