using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.AI.Agents;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.Taxation;
using CrestApps.OrchardCore.Taxation.AI;
using CrestApps.OrchardCore.Taxation.Core;
using CrestApps.OrchardCore.Taxation.Core.Models;
using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.Handlers;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Taxation.AI;

/// <summary>
/// The finance setup tools: a sales tax rule is added for one calculation method and takes only that method's inputs, a
/// tax table's rows replace the old ones and the handler checks them, and a table a rule uses is kept; each needs
/// Manage taxation. The finance-setup agent carries them and names every finance record kind.
/// </summary>
public sealed class FinanceSetupAIToolsTests
{
    [Fact]
    public async Task SaveTaxRule_RefusesACallerWithoutManageTaxation_OrNotSignedIn()
    {
        // Arrange
        await using var harness = await BuildAsync();
        var values = new Dictionary<string, object> { ["method"] = TaxCalculationMethodNames.Percentage, ["name"] = "State", ["taxType"] = "Sales Tax", ["rate"] = 6m };

        // Act
        var denied = await InvokeAsync(harness, new SaveTaxRuleTool(), values, TaxationToolTestContext.Caller("ViewContent"));
        var nobody = await InvokeAsync(harness, new SaveTaxRuleTool(), values, TaxationToolTestContext.Anonymous());

        // Assert
        Assert.Equal(TaxationAIToolBase.NotAllowedMessage, denied);
        Assert.Equal(TaxationAIToolBase.NotAllowedMessage, nobody);
        Assert.Empty(await ReadAsync(harness, async services => await services.GetRequiredService<INamedCatalog<TaxRule>>().GetAllAsync()));
    }

    [Fact]
    public async Task SaveTaxRule_AddsAPercentageRule_ThenChangesItsRate_AndKeepsTheMethod()
    {
        // Arrange
        await using var harness = await BuildAsync();

        // Act
        var added = await InvokeAsync(harness, new SaveTaxRuleTool(), new() { ["method"] = TaxCalculationMethodNames.Percentage, ["name"] = " Michigan state ", ["taxType"] = "Sales Tax", ["rate"] = 6m, ["effectiveFrom"] = "2026-01-01" });
        var id = JsonElement.Parse(added).GetProperty("id").GetString();
        var changed = await InvokeAsync(harness, new SaveTaxRuleTool(), new() { ["id"] = id, ["rate"] = 6.5m });
        var otherMethod = await InvokeAsync(harness, new SaveTaxRuleTool(), new() { ["id"] = id, ["method"] = TaxCalculationMethodNames.TaxTable });
        var tableOnPercentage = await InvokeAsync(harness, new SaveTaxRuleTool(), new() { ["id"] = id, ["taxTableId"] = "table-1" });

        // Assert
        var rule = await ReadAsync(harness, async services => await services.GetRequiredService<INamedCatalog<TaxRule>>().FindByIdAsync(id));

        Assert.True(JsonElement.Parse(changed).GetProperty("saved").GetBoolean());
        Assert.Equal(("Michigan state", TaxCalculationMethodNames.Percentage, 6.5m), (rule.Name, rule.Source, rule.Rate));
        Assert.Equal(new DateTime(2026, 1, 1), rule.EffectiveFromUtc);
        Assert.StartsWith("Nothing was saved: a rule's calculation method is chosen when it is created", otherMethod);
        Assert.Equal("Nothing was saved: the Percentage method takes no taxTableId.", tableOnPercentage);
    }

    [Fact]
    public async Task SaveTaxRule_LeavesTheChecksToTheHandler()
    {
        // Arrange
        await using var harness = await BuildAsync();

        // Act
        var result = await InvokeAsync(harness, new SaveTaxRuleTool(), new() { ["method"] = TaxCalculationMethodNames.Percentage, ["name"] = "No type", ["rate"] = 6m });

        // Assert
        Assert.Equal("Nothing was saved: Tax type is required.", result);
    }

    [Fact]
    public async Task SaveTaxTable_ReplacesTheRowsInOrder_AndTheHandlerRefusesOverlaps()
    {
        // Arrange
        await using var harness = await BuildAsync();

        // Act
        var added = await InvokeAsync(harness, new SaveTaxTableTool(), new()
        {
            ["name"] = "Brackets",
            ["rows"] = JsonSerializer.SerializeToElement(new object[]
            {
                new { minimum = 1000m, rate = 10m },
                new { minimum = 0m, maximum = 1000m, rate = 5m },
            }),
        });
        var id = JsonElement.Parse(added).GetProperty("id").GetString();
        var overlapping = await InvokeAsync(harness, new SaveTaxTableTool(), new()
        {
            ["id"] = id,
            ["rows"] = JsonSerializer.SerializeToElement(new object[]
            {
                new { minimum = 0m, maximum = 1000m, rate = 5m },
                new { minimum = 500m, maximum = 2000m, rate = 7m },
            }),
        });

        // Assert
        var table = await ReadAsync(harness, async services => await services.GetRequiredService<INamedCatalog<TaxTable>>().FindByIdAsync(id));

        Assert.Equal([0m, 1000m], table.Rows.Select(row => row.Minimum));
        Assert.StartsWith("Nothing was saved: The rows must not overlap.", overlapping);
    }

    [Fact]
    public async Task DeleteTaxTable_KeepsATableARuleUses_AndDeletesAnUnusedOne()
    {
        // Arrange
        await using var harness = await BuildAsync();
        await harness.RunAsync(async services =>
        {
            var tables = services.GetRequiredService<INamedCatalog<TaxTable>>();

            await tables.CreateAsync(new TaxTable { ItemId = "used", Name = "Used" });
            await tables.CreateAsync(new TaxTable { ItemId = "unused", Name = "Unused" });
            await services.GetRequiredService<INamedCatalog<TaxRule>>().CreateAsync(new TaxRule { ItemId = "rule-1", Name = "Rule", TaxTableId = "used" });
        });

        // Act
        var kept = await InvokeAsync(harness, new DeleteTaxTableTool(), new() { ["id"] = "used" });
        var deleted = await InvokeAsync(harness, new DeleteTaxTableTool(), new() { ["id"] = "unused" });

        // Assert
        Assert.Equal("Nothing was deleted: 1 tax rule(s) use the table. Change or delete those rules first.", kept);
        Assert.True(JsonElement.Parse(deleted).GetProperty("deleted").GetBoolean());
        Assert.NotNull(await ReadAsync(harness, async services => await services.GetRequiredService<INamedCatalog<TaxTable>>().FindByIdAsync("used")));
        Assert.Null(await ReadAsync(harness, async services => await services.GetRequiredService<INamedCatalog<TaxTable>>().FindByIdAsync("unused")));
    }

    [Fact]
    public async Task DeleteTaxRule_DeletesTheRule()
    {
        // Arrange
        await using var harness = await BuildAsync();
        await harness.RunAsync(async services => await services.GetRequiredService<INamedCatalog<TaxRule>>().CreateAsync(new TaxRule { ItemId = "rule-1", Name = "Rule", Source = TaxCalculationMethodNames.Percentage }));

        // Act
        var result = await InvokeAsync(harness, new DeleteTaxRuleTool(), new() { ["id"] = "rule-1" });

        // Assert
        Assert.True(JsonElement.Parse(result).GetProperty("deleted").GetBoolean());
        Assert.Null(await ReadAsync(harness, async services => await services.GetRequiredService<INamedCatalog<TaxRule>>().FindByIdAsync("rule-1")));
    }

    public static TheoryData<Type, string, bool> Tools => new()
    {
        { typeof(TaxRuleToolsAIStartup), SaveTaxRuleTool.TheName, false },
        { typeof(TaxRuleToolsAIStartup), DeleteTaxRuleTool.TheName, true },
        { typeof(TaxTablesAIToolsStartup), SaveTaxTableTool.TheName, false },
        { typeof(TaxTablesAIToolsStartup), DeleteTaxTableTool.TheName, true },
        { typeof(IncomeTaxAIToolsStartup), SaveIncomeTaxRuleTool.TheName, false },
        { typeof(IncomeTaxAIToolsStartup), DeleteIncomeTaxRuleTool.TheName, true },
        { typeof(IncomeTaxAIToolsStartup), VerifyIncomeTaxRuleTool.TheName, false },
        { typeof(TaxFormsAIToolsStartup), CheckTaxFormFormulaTool.TheName, false },
    };

    [Theory]
    [MemberData(nameof(Tools))]
    public void Tool_IsRegistered_ByItsFeature_WithItsTextsAndApproval(Type startupType, string toolName, bool requiresApproval)
    {
        // Act
        var tools = Register(startupType).GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools;
        var required = startupType.GetCustomAttributes(typeof(RequireFeaturesAttribute), inherit: false).Cast<RequireFeaturesAttribute>().Single();

        // Assert
        Assert.True(tools.TryGetValue(toolName, out var tool), $"The tool '{toolName}' is not registered.");
        Assert.False(string.IsNullOrWhiteSpace(tool.Title));
        Assert.False(string.IsNullOrWhiteSpace(tool.Description));
        Assert.Equal("Taxation", tool.Category);
        Assert.True(tool.IsSelectable());
        Assert.Equal(requiresApproval, tool.RequiresApproval);
        Assert.Equal(AIFeatureIds.Agent, Assert.Single(required.RequiredFeatureNames));
    }

    [Fact]
    public void TaxRuleAndTableKinds_NameTheirSaveAndDeleteTools()
    {
        // Act
        var kinds = Register(typeof(TaxRulesAIToolsStartup), typeof(IncomeTaxAIToolsStartup), typeof(TaxFormsAIToolsStartup)).GetRequiredService<IOptions<AIRecordKindOptions>>().Value.Kinds;

        // Assert
        Assert.Equal((false, SaveTaxRuleTool.TheName, DeleteTaxRuleTool.TheName), (kinds["taxRule"].CanWrite, kinds["taxRule"].SaveToolName, kinds["taxRule"].DeleteToolName));
        Assert.Equal((false, SaveTaxTableTool.TheName, DeleteTaxTableTool.TheName), (kinds["taxTable"].CanWrite, kinds["taxTable"].SaveToolName, kinds["taxTable"].DeleteToolName));
        Assert.Equal((false, SaveIncomeTaxRuleTool.TheName, DeleteIncomeTaxRuleTool.TheName), (kinds["incomeTaxRule"].CanWrite, kinds["incomeTaxRule"].SaveToolName, kinds["incomeTaxRule"].DeleteToolName));
        Assert.Equal(TaxationPermissions.ManageIncomeTaxRules.Name, kinds["incomeTaxRule"].Permission.Name);
        Assert.Equal((false, (string)null), (kinds["taxForm"].CanWrite, kinds["taxForm"].SaveToolName));
    }

    [Fact]
    public void FinanceSetupAgent_NamesEveryFinanceKind_AndCarriesTheSetupTools()
    {
        // Act
        var agent = Register(typeof(FinanceSetupAgentStartup)).GetRequiredService<IOptions<AIAgentOptions>>().Value.Agents[FinanceSetupAgentStartup.AgentName];

        // Assert
        Assert.InRange(agent.ToolNames.Count, 1, 20);
        Assert.Contains("saveRecord", agent.ToolNames);
        Assert.Contains(SaveIncomeTaxRuleTool.TheName, agent.ToolNames);

        foreach (var kind in new[] { "taxCategory", "taxType", "taxJurisdiction", "taxRule", "taxTable", "incomeTaxRule", "taxForm", "exchangeRate", "businessDocumentTemplate" })
        {
            Assert.Contains(kind, agent.Instructions);
        }
    }

    private static Task<CalendarTestHarness> BuildAsync()
        => CalendarTestHarness.CreateAsync(services =>
        {
            services.AddTaxationCore();
            services.AddSingleton<IHttpContextAccessor, HttpContextAccessor>();
            services.AddScoped<ICatalogEntryHandler<TaxRule>, TaxRuleHandler>();
            services.AddScoped<ICatalogEntryHandler<TaxTable>, TaxTableHandler>();
            services.AddSingleton<ITaxCalculationMethodProvider>(new DefaultTaxCalculationMethodProvider([new PercentageTaxCalculationMethod(), new TaxTableTaxCalculationMethod()]));
            services.Configure<TaxCalculationMethodOptions>(options =>
            {
                options.AddMethod(TaxCalculationMethodNames.Percentage);
                options.AddMethod(TaxCalculationMethodNames.TaxTable);
            });
        });

    private static ClaimsPrincipal Manager()
        => TaxationToolTestContext.Caller(TaxationPermissions.ManageTaxation.Name);

    private static Task<string> InvokeAsync(CalendarTestHarness harness, AIFunction tool, Dictionary<string, object> values, ClaimsPrincipal caller = null)
        => TaxationToolTestContext.InvokeAsync(harness, tool, values, caller ?? Manager());

    private static Task<T> ReadAsync<T>(CalendarTestHarness harness, Func<IServiceProvider, Task<T>> read)
        => harness.RunAsync(read, commit: false);

    private static ServiceProvider Register(params Type[] startupTypes)
    {
        var services = new ServiceCollection();

        foreach (var type in startupTypes)
        {
            var constructor = type.GetConstructors().Single();
            var localizer = Activator.CreateInstance(typeof(PassThroughStringLocalizer<>).MakeGenericType(type));

            ((StartupBase)constructor.Invoke([localizer])).ConfigureServices(services);
        }

        return services.BuildServiceProvider();
    }
}
