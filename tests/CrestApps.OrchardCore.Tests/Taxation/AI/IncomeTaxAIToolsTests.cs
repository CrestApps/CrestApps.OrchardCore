using System.Text.Json;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Taxation;
using CrestApps.OrchardCore.Taxation.AI;
using CrestApps.OrchardCore.Taxation.Core;
using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Localization;
using static CrestApps.OrchardCore.Tests.Taxation.AI.TaxationToolTestContext;

namespace CrestApps.OrchardCore.Tests.Taxation.AI;

/// <summary>
/// The income tax rule tools: a rule is added for one kind (source), takes only the values its kind owns, is checked by
/// its handler, and any change clears its verification, which verifyIncomeTaxRule sets or clears; each needs its own
/// income tax permission.
/// </summary>
public sealed class IncomeTaxAIToolsTests
{
    private static readonly string Manage = TaxationPermissions.ManageIncomeTaxRules.Name;

    [Fact]
    public async Task SaveIncomeTaxRule_IsRefused_WithoutTheIncomeTaxPermission()
    {
        // Arrange
        await using var harness = await BuildAsync();

        // Act
        var answer = await InvokeAsync(harness, new SaveIncomeTaxRuleTool(), NewRule(), Caller(TaxationPermissions.ManageTaxation.Name));

        // Assert
        Assert.Equal(TaxationAIToolBase.NotAllowedMessage, answer);
    }

    [Fact]
    public async Task SaveIncomeTaxRule_AddsAFlatRateRule_WithThePayersOwnRate_AndRefusesAValueItsKindDoesNotOwn()
    {
        // Arrange
        await using var harness = await BuildAsync();

        // Act
        var notOwned = await InvokeAsync(harness, new SaveIncomeTaxRuleTool(), new(NewRule()) { ["fixedAmount"] = 5m }, Caller(Manage));
        var added = await InvokeAsync(harness, new SaveIncomeTaxRuleTool(), new(NewRule()) { ["payerValue"] = "Rate" }, Caller(Manage));

        // Assert
        var rule = JsonElement.Parse(added).GetProperty("rule");

        Assert.StartsWith("Nothing was saved: a FlatRate rule takes no fixedAmount.", notOwned);
        Assert.Equal((IncomeTaxRuleSources.FlatRate, 6.2m, "Rate"), (rule.GetProperty("source").GetString(), rule.GetProperty("rate").GetDecimal(), rule.GetProperty("payerValue").GetString()));
        Assert.Equal("2026-01-01", rule.GetProperty("effectiveFrom").GetString());
    }

    [Fact]
    public async Task VerifyIncomeTaxRule_MarksTheRule_AndAChangeClearsTheMark()
    {
        // Arrange
        await using var harness = await BuildAsync();
        var id = JsonElement.Parse(await InvokeAsync(harness, new SaveIncomeTaxRuleTool(), NewRule(), Caller(Manage))).GetProperty("rule").GetProperty("id").GetString();

        // Act
        var verified = await InvokeAsync(harness, new VerifyIncomeTaxRuleTool(), new() { ["id"] = id, ["source"] = "IRS Publication 15 (2026)" }, Caller(TaxationPermissions.VerifyIncomeTaxRules.Name));
        var afterVerify = await FindRuleAsync(harness, id);
        await InvokeAsync(harness, new SaveIncomeTaxRuleTool(), new() { ["id"] = id, ["rate"] = 6.3m }, Caller(Manage));
        var afterChange = await FindRuleAsync(harness, id);

        // Assert
        Assert.True(JsonElement.Parse(verified).GetProperty("verified").GetBoolean());
        Assert.Equal(("IRS Publication 15 (2026)", true), (afterVerify.VerificationSource, afterVerify.IsVerified));
        Assert.Equal(6.3m, afterChange.Rate);
        Assert.False(afterChange.IsVerified);
    }

    [Theory]
    [InlineData("residency", "Nowhere", "give residency as Any, Resident or Nonresident.")]
    [InlineData("rate", 500, "Nothing was saved")]
    public async Task SaveIncomeTaxRule_RefusedChange_IsNotSavedByVerifyingTheRuleInTheSameMessage(string field, object value, string problem)
    {
        // Arrange
        await using var harness = await BuildAsync();
        var id = JsonElement.Parse(await InvokeAsync(harness, new SaveIncomeTaxRuleTool(), NewRule(), Caller(Manage))).GetProperty("rule").GetProperty("id").GetString();

        // Act
        var answers = await InvokeInOneMessageAsync(
            harness,
            Caller(Manage, TaxationPermissions.VerifyIncomeTaxRules.Name),
            (new SaveIncomeTaxRuleTool(), new() { ["id"] = id, ["enabled"] = false, [field] = value }),
            (new VerifyIncomeTaxRuleTool(), new() { ["id"] = id, ["source"] = "IRS Publication 15 (2026)" }));

        // Assert
        var stored = await FindRuleAsync(harness, id);

        Assert.StartsWith("Nothing was saved", answers[0], StringComparison.Ordinal);
        Assert.Contains(problem, answers[0], StringComparison.Ordinal);
        Assert.True(stored.IsVerified);
        Assert.True(stored.Enabled);
        Assert.Equal(6.2m, stored.Rate);
    }

    [Fact]
    public async Task DeleteIncomeTaxRule_DeletesTheRule()
    {
        // Arrange
        await using var harness = await BuildAsync();
        var id = JsonElement.Parse(await InvokeAsync(harness, new SaveIncomeTaxRuleTool(), NewRule(), Caller(Manage))).GetProperty("rule").GetProperty("id").GetString();

        // Act
        var answer = await InvokeAsync(harness, new DeleteIncomeTaxRuleTool(), new() { ["id"] = id }, Caller(Manage));

        // Assert
        Assert.True(JsonElement.Parse(answer).GetProperty("deleted").GetBoolean());
        Assert.Null(await FindRuleAsync(harness, id));
    }

    private static Dictionary<string, object> NewRule()
        => new()
        {
            ["source"] = IncomeTaxRuleSources.FlatRate,
            ["name"] = "Social Security (employee)",
            ["taxCode"] = "US-FICA-SS",
            ["jurisdiction"] = "US",
            ["category"] = IncomeTaxCategories.SocialInsurance,
            ["payer"] = "Employee",
            ["rate"] = 6.2m,
            ["effectiveFrom"] = "2026-01-01",
        };

    private static Task<IncomeTaxRule> FindRuleAsync(CalendarTestHarness harness, string id)
        => harness.RunAsync(async services => await services.GetRequiredService<IIncomeTaxRuleManager>().FindByIdAsync(id), commit: false);

    private static Task<CalendarTestHarness> BuildAsync()
        => CalendarTestHarness.CreateAsync(
            services =>
            {
                services.AddIncomeTaxCore();
                services.AddScoped<ICatalogEntryHandler<IncomeTaxRule>, IncomeTaxRuleHandler>();
                services.AddIncomeTaxRuleSource(
                    IncomeTaxRuleSources.FlatRate,
                    LocalizationSource.Create<IncomeTaxAIToolsTests>("Flat rate"),
                    LocalizationSource.Create<IncomeTaxAIToolsTests>("A rate on pay."),
                    TaxCalculationMethodNames.Percentage,
                    position: 10,
                    fields: IncomeTaxRuleSources.FlatRateFields);
            },
            IncomeTaxRuleIndexSchema.CreateAsync,
            indexProviders: [new IncomeTaxRuleIndexProvider()],
            collections: [TaxationConstants.IncomeTaxCollectionName]);
}
