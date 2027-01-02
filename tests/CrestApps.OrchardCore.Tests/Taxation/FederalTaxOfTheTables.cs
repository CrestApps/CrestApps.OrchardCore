using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Taxation.Core.UnitedStates;
using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Tests.Taxation;

/// <summary>
/// The federal tax of an earlier year, for a state whose printed tables deduct it. It is a figure of the test, read from
/// tests/fixtures/tax/US/&lt;year&gt;/percentage-method.json, and in effect on every date.
/// </summary>
internal static class FederalTaxOfTheTables
{
    /// <summary>
    /// Adds the federal rule of a year to the shipped rules of a state.
    /// </summary>
    /// <param name="shipped">The state's rules.</param>
    /// <param name="year">The year of the federal schedule.</param>
    public static void Add(ShippedTaxRules shipped, string year)
    {
        var file = JsonNode.Parse(File.ReadAllText(Path.Combine(ShippedTaxRules.Root(), "tests", "fixtures", "tax", "US", year, "percentage-method.json")))!;
        var rule = new IncomeTaxRule
        {
            ItemId = $"federal-{year}",
            Name = $"Federal income tax of {year}",
            TaxCode = "US-FIT",
            Jurisdiction = "US",
            Category = IncomeTaxCategories.IncomeTax,
            Payer = IncomeTaxPayer.Employee,
            Source = UnitedStatesIncomeTax.FormW4Method,
            Method = UnitedStatesIncomeTax.FormW4Method,
            UsesElections = true,
            Enabled = true,
            Tables = new(StringComparer.Ordinal),
            Parameters = new(StringComparer.Ordinal)
            {
                ["AdjustmentMarriedFilingJointly"] = file["adjustment"]!["MarriedFilingJointly"]!.GetValue<decimal>(),
                ["Adjustment"] = file["adjustment"]!["other"]!.GetValue<decimal>(),
            },
        };

        foreach (var (status, rows) in file["schedules"]!.AsObject())
        {
            var brackets = rows!.AsArray().Select(row => (From: row!["from"]!.GetValue<decimal>(), Rate: row["rate"]!.GetValue<decimal>())).ToList();
            var table = new TaxTable
            {
                ItemId = $"federal-{year}-{status}",
                Name = $"Federal withholding of {year}: {status}",
                Rows = [.. brackets.Select((bracket, index) => new TaxTableRow
                {
                    Minimum = bracket.From,
                    Maximum = index + 1 < brackets.Count ? brackets[index + 1].From : null,
                    Rate = bracket.Rate / 100m,
                })],
            };

            shipped.Tables.Add(table);
            rule.Tables[status] = table.ItemId;
            rule.Tables[$"{status}.Step2"] = table.ItemId;
        }

        shipped.Rules.Add(rule);
    }
}
