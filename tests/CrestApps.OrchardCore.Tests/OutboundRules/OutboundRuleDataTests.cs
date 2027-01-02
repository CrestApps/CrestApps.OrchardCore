using System.Text.Json;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Data;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.Tests.Architecture;
using Json.Schema;
using static CrestApps.OrchardCore.Tests.OutboundRules.OutboundRulesKit;

namespace CrestApps.OrchardCore.Tests.OutboundRules;

/// <summary>
/// The rule files that come with the platform, and what the loader refuses.
/// </summary>
public sealed class OutboundRuleDataTests
{
    private const string Jurisdictions = """[{ "code": "US", "name": "United States", "coverage": "Researched", "timeZoneIds": ["America/New_York"] }]""";

    private static readonly string[] _states =
    [
        "AL", "AK", "AZ", "AR", "CA", "CO", "CT", "DE", "FL", "GA", "HI", "ID", "IL", "IN", "IA", "KS", "KY", "LA", "ME", "MD", "MA", "MI", "MN", "MS", "MO",
        "MT", "NE", "NV", "NH", "NJ", "NM", "NY", "NC", "ND", "OH", "OK", "OR", "PA", "RI", "SC", "SD", "TN", "TX", "UT", "VT", "VA", "WA", "WV", "WI", "WY",
        "DC", "PR", "VI", "GU", "MP", "AS",
    ];

    private static readonly string[] _provinces = ["AB", "BC", "MB", "NB", "NL", "NS", "NT", "NU", "ON", "PE", "QC", "SK", "YT"];

    [Fact]
    public void EveryStateTerritoryAndProvince_IsResearched()
    {
        // Act
        var missing = _states.Select(state => $"US-{state}")
            .Concat(_provinces.Select(province => $"CA-{province}"))
            .Where(code => RuleSet.GetJurisdiction(code) is null or { Coverage: OutboundJurisdictionCoverage.NotResearched });

        // Assert
        Assert.Empty(missing);
    }

    [Fact]
    public void EveryRuleFile_KeepsToTheSchemaTheFilesAreWrittenWith()
    {
        // Arrange: the schema guides whoever edits a file; a file it refuses, or a wrong one it takes, misleads them.
        var folder = Path.Combine(ProjectReferenceRulesTests.FindRepositoryRoot(), "src", "Core", "CrestApps.OrchardCore.OutboundRules.Core", "RuleData");
        var schema = JsonSchema.FromText(File.ReadAllText(Path.Combine(folder, "outbound-rule.schema.json")));
        var files = Directory.GetFiles(folder, "*.json", SearchOption.AllDirectories).Where(path => Path.GetDirectoryName(path) != folder).ToArray();

        // Act
        var refused = files.Where(path => !Keeps(schema, File.ReadAllText(path))).Select(path => Path.GetRelativePath(folder, path));

        // Assert
        Assert.Equal(RuleSet.Definitions.Count, files.Length);
        Assert.Empty(refused);
        Assert.False(Keeps(schema, File.ReadAllText(files[0]).Replace("\"jurisdiction\"", "\"place\"", StringComparison.Ordinal)));
    }

    [Fact]
    public void NoRule_SaysThatItWasReviewed()
    {
        // No lawyer has read these files yet. The change that says one has brings the name and the reference of the review.
        // Assert
        Assert.All(RuleSet.Definitions, definition => Assert.Equal(OutboundReviewStatus.Unreviewed, definition.Review.Status));
        Assert.All(RuleSet.Definitions, definition => Assert.NotEmpty(definition.Questions));
    }

    [Fact]
    public void EveryPlaceThatClosesOnHolidays_HasThemForTwoYears()
    {
        // Arrange
        var closing = RuleSet.Definitions
            .Where(definition => definition.Family == OutboundRuleFamilies.Hours && definition.Statement.Contains("holiday", StringComparison.Ordinal))
            .Select(definition => RuleSet.GetJurisdiction(definition.Jurisdiction))
            .ToArray();

        // Act
        var dates = closing.Select(place => (place.Code, Count: OutboundHolidayCalendar.GetClosedDates(place.Holidays, 2027, 2028).Count())).ToArray();

        // Assert
        Assert.Equal(6, closing.Length);
        Assert.All(dates, place => Assert.True(place.Count >= 20, $"{place.Code} has {place.Count} holidays."));
    }

    [Fact]
    public void TheVersion_ChangesWithTheContent_AndNotWithLineEndings()
    {
        // Arrange
        var files = new Dictionary<string, string>(EmbeddedOutboundRuleSetProvider.ReadFiles());
        var windows = files.ToDictionary(file => file.Key, file => file.Value.Replace("\n", "\r\n", StringComparison.Ordinal));
        var changed = new Dictionary<string, string>(files);
        changed["US/us-hours.json"] = changed["US/us-hours.json"].Replace("21:00:00", "20:00:00", StringComparison.Ordinal);

        // Act & Assert
        Assert.Equal(RuleSet.Version, OutboundRuleSetReader.Read(windows).Version);
        Assert.NotEqual(RuleSet.Version, OutboundRuleSetReader.Read(changed).Version);
        Assert.NotEqual(
            RuleSet.Definitions.Single(definition => definition.Id == "us-hours").Hash,
            OutboundRuleSetReader.Read(changed).Definitions.Single(definition => definition.Id == "us-hours").Hash);
    }

    [Theory]
    [InlineData("""{ "effectiveFrom": "2020-01-01", "parameters": { "maximumDays": 30 } }, { "effectiveFrom": "2021-01-01", "parameters": { "maximumDays": 20 } }""", "overlaps")]
    [InlineData("""{ "effectiveFrom": "2020-01-01", "effectiveTo": "2020-12-30", "parameters": { "maximumDays": 30 } }, { "effectiveFrom": "2021-01-01", "parameters": { "maximumDays": 20 } }""", "gap")]
    [InlineData("""{ "effectiveFrom": "2020-01-01", "effectiveTo": "2019-01-01", "parameters": { "maximumDays": 30 } }""", "ends before it begins")]
    [InlineData("""{ "effectiveFrom": "2020-13-01", "parameters": { "maximumDays": 30 } }""", "us-test.json")]
    [InlineData("""{ "effectiveFrom": "2020-01-01", "parameters": { "maximumDays": 0 } }""", "days a request counts")]
    [InlineData("""{ "effectiveFrom": "2020-01-01", "parameters": { "unknown": 1 } }""", "unknown")]
    [InlineData("", "no version")]
    public void AVersionThatContradictsItself_IsRefused(string versions, string problem)
    {
        // Act
        var exception = Assert.Throws<OutboundRuleDataException>(() => OutboundRuleSetReader.Read(Files(Rule(versions))));

        // Assert
        Assert.Contains(problem, exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"family\": \"requested-callback\"", "\"family\": \"weather\"", "isn't a family")]
    [InlineData("\"sources\": [{", "\"sources\": [], \"questions\": [\"", "us-test.json")]
    [InlineData("https://example.com/law", "not an address", "web address")]
    [InlineData("\"reviewDue\": \"2027-06-30\"", "\"reviewer\": \"Nobody\"", "day to review it again")]
    [InlineData("\"status\": \"Unreviewed\"", "\"status\": \"Reviewed\"", "names who reviewed it")]
    [InlineData("\"jurisdiction\": \"US\"", "\"jurisdiction\": \"US-ZZ\"", "isn't listed")]
    public void ARuleWithoutItsEvidence_IsRefused(string original, string replacement, string problem)
    {
        // Arrange
        var rule = Rule("""{ "effectiveFrom": "2020-01-01", "parameters": { "maximumDays": 30 } }""");
        Assert.Contains(original, rule, StringComparison.Ordinal);

        // Act
        var exception = Assert.Throws<OutboundRuleDataException>(() => OutboundRuleSetReader.Read(Files(rule.Replace(original, replacement, StringComparison.Ordinal))));

        // Assert
        Assert.Contains(problem, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ANewVersion_AppliesFromMidnightAtThePlace()
    {
        // Arrange: on 25 November 2026 the federal rule about stops changed.
        var rule = RuleSet.Definitions.Single(definition => definition.Id == "us-revocation");
        var request = Selling(OutboundTechnology.AutomatedDialing, ConsentChannels.Sms);

        // Act
        var before = Version("America/Los_Angeles", "2026-11-24T23:59:59");
        var after = Version("America/Los_Angeles", "2026-11-25T00:00:00");

        // Assert
        Assert.Equal(new DateOnly(2025, 4, 11), before);
        Assert.Equal(new DateOnly(2026, 11, 25), after);

        DateOnly? Version(string timeZoneId, string time)
        {
            var facts = new CrestApps.OrchardCore.OutboundRules.Facts.OutboundFacts([Site(), At(("US-CA", [timeZoneId]))]);
            var context = new CrestApps.OrchardCore.OutboundRules.Rules.OutboundRuleContext(request, facts, RuleSet, Local(timeZoneId, time));

            return context.GetRules(OutboundRuleFamilies.Revocation).Single(applicable => applicable.Definition == rule).Version.EffectiveFrom;
        }
    }

    [Fact]
    public void AReview_CountsThroughItsLastDay()
    {
        // Arrange
        var facts = Facts("US-GA").With(Site(site => Array.ForEach(site.Confirmations, confirmation => confirmation.ReviewDue = new DateOnly(2027, 3, 31))));

        // Act
        var lastSecond = Evaluate(Selling(OutboundTechnology.AutomatedDialing), facts, Local("America/New_York", "2027-03-31T20:59:59"));
        var nextDay = Evaluate(Selling(OutboundTechnology.AutomatedDialing), facts, Local("America/New_York", "2027-04-01T00:00:00"));
        var byHand = Evaluate(Selling(), facts, Local("America/New_York", "2027-04-01T10:00:00"));

        // Assert
        Assert.Equal(OutboundOutcome.Allowed, lastSecond.Outcome);
        Assert.Equal(OutboundReasonCodes.RuleExpired, nextDay.ReasonCode);
        Assert.Equal(OutboundOutcome.Allowed, byHand.Outcome);
    }

    [Fact]
    public void RulesNobodyReviewed_RefuseAutomatedMarketing_AndLetAPersonDial()
    {
        // Arrange
        var facts = Facts("US-GA").With(Site(site => site.Confirmations = []));
        var noon = Local("America/New_York", "2027-01-05T12:00:00");

        // Act
        var dialer = Evaluate(Selling(OutboundTechnology.AutomatedDialing), facts, noon);
        var byHand = Evaluate(Selling(), facts, noon);

        // Assert
        Assert.Equal(OutboundOutcome.Refused, dialer.Outcome);
        Assert.Contains(dialer.Results, result => result.ReasonCode == OutboundReasonCodes.RulesNotReviewed && result.Detail == "place:US-GA");
        Assert.Equal(OutboundOutcome.Allowed, byHand.Outcome);
    }

    private static Dictionary<string, string> Files(string rule)
        => new()
        {
            ["jurisdictions.json"] = Jurisdictions,
            ["US/us-test.json"] = rule,
        };

    private static string Rule(string versions)
        => $$"""
        {
          "id": "us-test",
          "jurisdiction": "US",
          "family": "requested-callback",
          "statement": "A callback counts for some days.",
          "versions": [{{versions}}],
          "sources": [{ "instrument": "A law", "url": "https://example.com/law", "readOn": "2027-01-02" }],
          "review": { "status": "Unreviewed", "reviewDue": "2027-06-30" }
        }
        """;

    private static bool Keeps(JsonSchema schema, string json)
    {
        using var document = JsonDocument.Parse(json);

        return schema.Evaluate(document.RootElement).IsValid;
    }
}
