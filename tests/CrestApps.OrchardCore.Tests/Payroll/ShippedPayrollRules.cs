using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Taxation;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// The pay a state counts differently, the tipped occupations and the new hire rules of the shipped recipes. Tests take
/// them from here, never from a copy.
/// </summary>
internal static class ShippedPayrollRules
{
    public static List<PayCodeStateRule> StateRules()
        => Read<PayCodeStateRule>("payroll-state-pay-rules-us", PayrollConstants.PayCodeStateRulesRecipeStepName, "Rules");

    public static List<TippedOccupation> TippedOccupations()
        => Read<TippedOccupation>("payroll-tipped-occupations-us", PayrollConstants.TippedOccupationsRecipeStepName, "Occupations");

    public static List<NewHireReportingRule> NewHireRules()
        => Read<NewHireReportingRule>("payroll-new-hire-rules-us", PayrollConstants.NewHireReportingRulesRecipeStepName, "Rules");

    public static IReadOnlyList<JsonObject> Data(string recipe, string step, string entries)
        => [.. CatalogRecipeSeeder.Entries(
            JsonNode.Parse(File.ReadAllText(Path.Combine(ShippedTaxRules.Root(), "src", "Modules", "CrestApps.OrchardCore.Payroll", "Recipes", recipe + ".recipe.json"))),
            step,
            entries)];

    public static Task SeedAsync(CalendarTestHarness harness)
        => harness.RunAsync(async services =>
        {
            await AddAsync(services.GetService<PayCodeStateRuleStore>(), StateRules());
            await AddAsync(services.GetService<TippedOccupationStore>(), TippedOccupations());
            await AddAsync(services.GetService<NewHireReportingRuleStore>(), NewHireRules());
        });

    private static List<T> Read<T>(string recipe, string step, string entries)
        => [.. Data(recipe, step, entries).Select(data => data.Deserialize<T>(CatalogDeploymentSerializer.Options))];

    private static async Task AddAsync<T>(ICatalog<T> store, List<T> records)
        where T : CatalogItem
    {
        foreach (var record in store is null ? [] : records)
        {
            await store.CreateAsync(record);
        }
    }
}
