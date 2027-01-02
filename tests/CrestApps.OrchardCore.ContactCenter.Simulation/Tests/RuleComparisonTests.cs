using System.Globalization;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Data;
using CrestApps.OrchardCore.Testing.Simulation;

namespace CrestApps.OrchardCore.ContactCenter.Simulation.Tests;

/// <summary>
/// The gate and a second reading of the laws agree about random contacts.
/// </summary>
public sealed class RuleComparisonTests(ITestOutputHelper output)
{
    /// <summary>
    /// The environment variable with how many contacts are compared.
    /// </summary>
    private const string CountVariable = "CRESTAPPS_RULE_CONTACTS";

    private static readonly SimulationSeed _seed = SimulationSeed.Parse("v1:0000000000001738");

    // Nothing changes without these. The hours are those of the whole country, a stop already counts in the channel it was
    // said in, and the gate itself asks for a request that isn't older than 30 days.
    private static readonly string[] _rulesAnotherRuleCovers =
    [
        "ca-requested-callback",
        "ca-revocation",
        "us-ne-device-hours",
        "us-ny-hours",
        "us-requested-callback",
        "us-va-hours",
        "us-va-revocation",
    ];

    [Fact]
    public void Run_RandomContacts_TheGateAndTheReferenceAgree()
    {
        // Arrange
        var count = int.TryParse(Environment.GetEnvironmentVariable(CountVariable), CultureInfo.InvariantCulture, out var value) ? value : 200_000;

        // Act
        var comparison = RuleComparison.Run(new GateReader(), _seed, count);

        // Assert
        output.WriteLine($"{comparison.Count} contacts: {comparison.AllowedCount} lawful and allowed, {comparison.StricterCount} stopped by a company's own settings, {comparison.Differences.Count} differences.");

        foreach (var group in comparison.Differences.GroupBy(difference => difference.Subject).OrderByDescending(group => group.Count()).Take(20))
        {
            output.WriteLine($"{group.Count()} x {group.First()}");
        }

        Assert.Empty(comparison.Differences.Where(difference => difference.IsUnlawful).Take(1));
        Assert.Empty(comparison.Differences.Take(1));
        Assert.Empty(comparison.Unrepeatable.Take(1));

        // Both answers have to be common, or agreeing means little.
        Assert.InRange((double)comparison.AllowedCount / count, 0.1, 0.9);
    }

    [Fact]
    public void Run_WithoutOneRule_IsNoticed()
    {
        // Arrange
        string[] families =
        [
            OutboundRuleFamilies.Consent,
            OutboundRuleFamilies.Frequency,
            OutboundRuleFamilies.Hours,
            OutboundRuleFamilies.ReassignedNumber,
            OutboundRuleFamilies.Registry,
            OutboundRuleFamilies.RequestedCallback,
            OutboundRuleFamilies.Revocation,
        ];

        var rules = GateReader.ProductRules;
        var checkedRules = rules.Definitions.Where(rule => families.Contains(rule.Family)).ToArray();

        // Act
        var unnoticed = checkedRules
            .Where(left => RuleComparison
                .Run(new GateReader(new OutboundRuleSet("one-less", rules.Definitions.Where(rule => rule != left), rules.Jurisdictions)), _seed, 200_000, untilFirst: true)
                .Differences
                .Count == 0)
            .Select(rule => rule.Id)
            .ToArray();

        // Assert
        output.WriteLine($"{checkedRules.Length} rules. Not noticed: {string.Join(", ", unnoticed)}");
        Assert.Equal(_rulesAnotherRuleCovers, unnoticed);
    }
}
