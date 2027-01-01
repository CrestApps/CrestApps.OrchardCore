using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Taxation.Core.Models;
using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Tests.Taxation;

/// <summary>
/// What the 'Payroll tax updates' page says of the rules that ship and the site's own.
/// </summary>
public sealed class ShippedIncomeTaxComparisonTests
{
    [Fact]
    public void ASiteWithoutTheYear_IsOfferedAllOfIt()
    {
        var set = ShippedIncomeTaxComparison.Compare("us-in-2027", Recipe("us-in-2027"), [], []);

        Assert.Equal("US-IN", set.Jurisdiction);
        Assert.Equal(2027, set.Year);
        Assert.Equal(set.Entries.Count, set.New);
    }

    [Fact]
    public void ASiteWithTheShippedRules_HasNothingToAdd_WhateverItSaysOfThem()
    {
        var (recipe, rules, tables) = Site("us-in-2027");

        rules[0].Name = "Our name for it";
        rules[0].Enabled = false;
        rules[0].VerifiedUtc = new DateTime(2027, 1, 5, 0, 0, 0, DateTimeKind.Utc);

        var set = ShippedIncomeTaxComparison.Compare("us-in-2027", recipe, rules, tables);

        Assert.Equal(0, set.New);
        Assert.Empty(set.Entries.SelectMany(entry => entry.Differences));
    }

    [Fact]
    public void ARuleChangedOnTheSite_IsShownSideBySide()
    {
        var (recipe, rules, tables) = Site("us-in-2027");
        var county = rules.Single(rule => rule.TaxCode == "US-IN-CIT");
        var shipped = county.Parameters["LocalRate.02"];

        county.Parameters["LocalRate.02"] = shipped + 1m;

        // It was entered by hand, so it has an id of its own: the code and the first day find it.
        county.ItemId = "4000000000000000000000000z";

        var different = Assert.Single(ShippedIncomeTaxComparison.Compare("us-in-2027", recipe, rules, tables).Entries, entry => entry.State == ShippedIncomeTaxState.Different);
        var difference = Assert.Single(different.Differences);

        Assert.Equal("LocalRate.02", difference.Field);
        Assert.Equal(shipped, decimal.Parse(difference.Shipped, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(shipped + 1m, decimal.Parse(difference.Site, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void ARecordsDifferences_AreTheMembersAndTheItemsThatChanged()
    {
        IncomeTaxCoverage Tax(string code, params string[] except)
            => new() { ItemId = "tax", TaxCode = code, Jurisdiction = "US-IN", ExceptJurisdictions = [.. except] };

        var data = JsonNode.Parse("""{ "ItemId": "tax", "TaxCode": "US-IN-CIT", "Jurisdiction": "US-IN", "ExceptJurisdictions": ["A", "B", "C"], "CollectedBy": "" }""")!.AsObject();
        var shipped = Tax("US-IN-CIT", "A", "B", "C");

        var added = ShippedIncomeTaxComparison.CompareRecord(data, "County", shipped, null);
        var same = ShippedIncomeTaxComparison.CompareRecord(data, "County", shipped, Tax("US-IN-CIT", "A", "B", "C"));
        var different = ShippedIncomeTaxComparison.CompareRecord(data, "County", shipped, Tax("US-IN-CIT", "A", "C", "D"));

        Assert.True(added.IsChosen([]));
        Assert.Equal(ShippedIncomeTaxState.Same, same.State);
        Assert.Equal(new ShippedIncomeTaxDifference("ExceptJurisdictions", "D", "B"), Assert.Single(different.Differences));
        Assert.False(different.IsChosen([]));
        Assert.True(different.IsChosen(["tax"]));
    }

    [Fact]
    public void EveryShippedSet_IsTheSameAsItselfOnASite()
    {
        foreach (var name in ShippedTaxRules.Names())
        {
            var (recipe, rules, tables) = Site(name);
            var set = ShippedIncomeTaxComparison.Compare(name, recipe, rules, tables);

            Assert.All(set.Entries, entry => Assert.True(entry.State == ShippedIncomeTaxState.Same, $"{name}: {entry.Name} {string.Join("; ", entry.Differences)}"));
            Assert.EndsWith(set.Year.ToString(System.Globalization.CultureInfo.InvariantCulture), name, StringComparison.Ordinal);
        }
    }

    private static (JsonNode Recipe, List<IncomeTaxRule> Rules, List<TaxTable> Tables) Site(string name)
    {
        var recipe = Recipe(name);
        var steps = recipe["steps"].AsArray().OfType<JsonObject>().ToList();

        return (recipe,
            [.. steps.SelectMany(step => step["Rules"] as JsonArray ?? []).Select(rule => rule.Deserialize<IncomeTaxRule>(JOptions.Default))],
            [.. steps.SelectMany(step => step["TaxTables"] as JsonArray ?? []).Select(table => table.Deserialize<TaxTable>(JOptions.Default))]);
    }

    private static JsonNode Recipe(string name)
        => JsonNode.Parse(File.ReadAllText(Path.Combine(ShippedTaxRules.Root(), "src", "Modules", "CrestApps.OrchardCore.Taxation", "Recipes", $"income-tax-{name}.recipe.json")));
}
