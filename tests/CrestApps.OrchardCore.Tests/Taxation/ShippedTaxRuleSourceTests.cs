using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Tests.Taxation;

/// <summary>
/// No figure ships without the official document it was read from: every rule of every income tax recipe names a source
/// of the register (tests/fixtures/tax/sources.json) that covers its days, ends with a year, and claims no more
/// evidence than the repository holds.
/// </summary>
public sealed class ShippedTaxRuleSourceTests
{
    private static readonly string _fixtures = Path.Combine(ShippedTaxRules.Root(), "tests", "fixtures", "tax");
    private static readonly Dictionary<string, JsonObject> _register = JsonNode.Parse(File.ReadAllText(Path.Combine(_fixtures, "sources.json")))!["sources"]!.AsArray().ToDictionary(source => source!["id"]!.GetValue<string>(), source => source!.AsObject());

    public static TheoryData<string> Recipes()
        => [.. ShippedTaxRules.Names()];

    [Theory]
    [MemberData(nameof(Recipes))]
    public void EveryShippedRule_NamesTheDocumentOfItsFigures(string recipe)
    {
        var problems = ShippedTaxRules.Read(recipe).Rules.SelectMany(rule => ProblemsOf(rule, _register)).ToList();

        Assert.True(problems.Count == 0, string.Join('\n', problems));
    }

    [Fact]
    public void ARuleWithoutASource_WithoutALastDay_OrOnAnOldEdition_IsRefused()
    {
        var rule = ShippedTaxRules.Read("united-states-2027").Rules.Single(candidate => candidate.TaxCode == "US-FIT");

        Assert.Empty(ProblemsOf(rule, _register));

        rule.EffectiveTo = null;
        Assert.Contains("last day", Assert.Single(ProblemsOf(rule, _register)), StringComparison.Ordinal);

        rule.EffectiveTo = new DateOnly(2027, 12, 31);
        rule.SourceId = "p15t-2026";
        Assert.Contains("doesn't cover", Assert.Single(ProblemsOf(rule, _register)), StringComparison.Ordinal);

        rule.SourceId = null;
        Assert.Contains("no source", Assert.Single(ProblemsOf(rule, _register)), StringComparison.Ordinal);

        rule.SourceId = "p15t-2027";
        rule.Evidence = IncomeTaxEvidence.Checked;
        Assert.Contains("evidence", Assert.Single(ProblemsOf(rule, _register)), StringComparison.Ordinal);
    }

    [Fact]
    public void TheRulesThatShip_AreListedWithTheirDocuments()
    {
        var shown = JsonNode.Parse(File.ReadAllText(Path.Combine(ShippedTaxRules.Root(), "src", "Core", "CrestApps.OrchardCore.Taxation.Core", "Resources", "income-tax-sources.json")))!.AsArray().Select(source => source!["id"]!.GetValue<string>()).ToHashSet(StringComparer.Ordinal);
        var named = ShippedTaxRules.Names().SelectMany(name => ShippedTaxRules.Read(name).Rules).Select(rule => rule.SourceId)
            .Concat(ShippedTaxRules.Agreements().Select(agreement => agreement.SourceId).OfType<string>()).ToHashSet(StringComparer.Ordinal);

        Assert.True(named.SetEquals(shown), "Run utilities/payroll-tax/build_source_register.py.");

        // One value the register can't read would hide every document.
        Assert.All(named, id => Assert.False(string.IsNullOrEmpty(IncomeTaxSources.Find(id)?.Title), id));
    }

    private static IEnumerable<string> ProblemsOf(IncomeTaxRule rule, Dictionary<string, JsonObject> register)
    {
        var name = FormattableString.Invariant($"{rule.TaxCode} from {rule.EffectiveFrom:yyyy-MM-dd}");

        if (rule.EffectiveTo is not { } last || last.Year != rule.EffectiveFrom.Year)
        {
            yield return $"{name} needs a last day in the year it starts, so a pay run stops when the next year's figures are missing.";

            yield break;
        }

        if (rule.SourceId is null || !register.TryGetValue(rule.SourceId, out var source))
        {
            yield return $"{name} has no source of the register ({rule.SourceId}).";

            yield break;
        }

        var starts = DateOf(source, "effectiveFrom");
        var ends = DateOf(source, "effectiveTo");

        if (starts > last || ends < last)
        {
            yield return $"{name}: the edition of {rule.SourceId} doesn't cover its days.";
        }

        var compared = source["sha256"] is not null && !string.IsNullOrEmpty(rule.SourcePage) && Directory.Exists(Path.Combine(_fixtures, rule.Jurisdiction))
            && Directory.EnumerateFiles(Path.Combine(_fixtures, rule.Jurisdiction), "*", SearchOption.AllDirectories).Any(path => Path.GetFileName(path) is "cells.csv" or "examples.json");
        var most = compared ? IncomeTaxEvidence.Compared : IncomeTaxEvidence.Entered;

        if (rule.Evidence is IncomeTaxEvidence.None || rule.Evidence > most)
        {
            yield return $"{name} claims the evidence {rule.Evidence}; the repository holds what {most} asks for.";
        }
    }

    private static DateOnly? DateOf(JsonObject source, string name)
        => source[name]?.GetValue<string>() is { } value ? DateOnly.Parse(value, System.Globalization.CultureInfo.InvariantCulture) : null;
}
