using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates.WageFiles;
using CrestApps.OrchardCore.Payroll.Migrations;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Taxation;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Environment.Shell.Builders;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// The pay a state counts differently, the tipped occupations, the new hire rules and the layouts of the agencies' files
/// of the shipped recipes. Tests take them from here, never from a copy.
/// </summary>
internal static class ShippedPayrollRules
{
    private static readonly Lazy<List<PayrollFileLayout>> _layouts = new(FileLayouts);

    public static List<PayCodeStateRule> StateRules()
        => Read<PayCodeStateRule>("payroll-state-pay-rules-us", PayrollConstants.PayCodeStateRulesRecipeStepName, "Rules");

    public static List<TippedOccupation> TippedOccupations()
        => Read<TippedOccupation>("payroll-tipped-occupations-us", PayrollConstants.TippedOccupationsRecipeStepName, "Occupations");

    public static List<NewHireReportingRule> NewHireRules()
        => Read<NewHireReportingRule>("payroll-new-hire-rules-us", PayrollConstants.NewHireReportingRulesRecipeStepName, "Rules");

    public static List<PayrollFileLayout> FileLayouts()
        => [.. PayrollFileLayoutMigrations.RecipeFileNames.SelectMany(name => Read<PayrollFileLayout>(name[..^".recipe.json".Length], PayrollConstants.PayrollFileLayoutsRecipeStepName, "Layouts"))];

    public static StateW2Layout StateW2(string state)
        => PayrollFileLayoutReader.RequireStateW2(Layout(PayrollFileLayoutFormat.StateW2, state, 2026), state);

    public static StateWageFileLayout StateWages(string file)
        => PayrollFileLayoutReader.StateWages(Layout(PayrollFileLayoutFormat.StateWages, file, 2027));

    public static IrisContractorLayout ContractorForms(int year)
        => Layout(PayrollFileLayoutFormat.ContractorForms, "US", year) is { } record ? PayrollFileLayoutReader.ContractorForms(record) : null;

    public static PayrollFileLayout Layout(PayrollFileLayoutFormat format, string file, int year)
        => PayrollFileLayoutReader.Find(_layouts.Value, format, file, year);

    /// <summary>
    /// A manager that finds the shipped file layouts.
    /// </summary>
    public static IPayrollFileLayoutManager LayoutManager()
    {
        var manager = new Mock<IPayrollFileLayoutManager>();

        manager.Setup(value => value.FindForAsync(It.IsAny<PayrollFileLayoutFormat>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PayrollFileLayoutFormat format, string file, int year, CancellationToken _) => Layout(format, file, year));
        manager.Setup(value => value.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync(_layouts.Value);

        return manager.Object;
    }

    /// <summary>
    /// Runs something in the scope of a site that has the shipped file layouts: a file format finds them in its scope.
    /// </summary>
    public static async Task<T> WithFileLayoutsAsync<T>(Func<Task<T>> run)
    {
        var clock = new Mock<ILocalClock>();

        clock.Setup(value => value.GetLocalNowAsync()).ReturnsAsync(new DateTimeOffset(2027, 7, 15, 9, 0, 0, TimeSpan.Zero));

        await using var services = new ServiceCollection().AddSingleton(LayoutManager()).AddSingleton(clock.Object).BuildServiceProvider();
        T result = default;

        await new ShellScope(new ShellContext { ServiceProvider = services }).UsingServiceScopeAsync(async _ => result = await run());

        return result;
    }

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
            await AddAsync(services.GetService<PayrollFileLayoutStore>(), FileLayouts());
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
