using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Calculation;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Core.TaxForms;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Migrations;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Tests.Taxation;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// The pay a state counts differently, the tipped occupations and the new hire rules as records: what the recipes add,
/// what the site may save, and a rule that ends.
/// </summary>
public sealed class PayrollRuleRecordsTests
{
    [Fact]
    public async Task TheRecipes_AddWhatTheCodeHad_AndLeaveAnEditedRecordAlone()
    {
        await using var harness = await PayRunTests.CreateHarnessAsync(services => services.AddTippedOccupationsCore(), withShippedRecords: false);

        static async Task<int[]> SeedAsync(IServiceProvider services)
            =>
            [
                await CatalogRecipeSeeder.SeedAsync(services.GetRequiredService<IPayCodeStateRuleManager>(), ShippedPayrollRules.Data("payroll-state-pay-rules-us", PayrollConstants.PayCodeStateRulesRecipeStepName, "Rules"), null),
                await CatalogRecipeSeeder.SeedAsync(services.GetRequiredService<ITippedOccupationManager>(), ShippedPayrollRules.Data("payroll-tipped-occupations-us", PayrollConstants.TippedOccupationsRecipeStepName, "Occupations"), null),
                await CatalogRecipeSeeder.SeedAsync(services.GetRequiredService<INewHireReportingRuleManager>(), ShippedPayrollRules.Data("payroll-new-hire-rules-us", PayrollConstants.NewHireReportingRulesRecipeStepName, "Rules"), null),
            ];

        int[] added = await harness.RunAsync(SeedAsync);

        Assert.Equal([7, 72, 13], added);

        await harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<INewHireReportingRuleManager>();
            var maine = (await manager.ListAsync(TestContext.Current.CancellationToken)).Single(rule => rule.Jurisdiction == "US-ME");

            maine.Days = 5;
            await manager.UpdateAsync(maine);
        });

        added = await harness.RunAsync(SeedAsync);

        Assert.Equal([0, 0, 0], added);
        Assert.Equal(5, await harness.RunAsync(async services => (await services.GetRequiredService<INewHireReportingRuleManager>().ListAsync(TestContext.Current.CancellationToken)).Single(rule => rule.Jurisdiction == "US-ME").Days));
    }

    [Fact]
    public async Task ARecordThatWouldBeReadTwoWays_IsRefused()
    {
        await using var harness = await PayRunTests.CreateHarnessAsync(services => services.AddTippedOccupationsCore());

        await harness.RunAsync(async services =>
        {
            async Task<bool> AcceptsAsync<T>(CrestApps.Core.Services.ICatalogManager<T> manager, string json)
                => (await manager.ValidateAsync(await manager.NewAsync(JsonNode.Parse(json)))).Succeeded;

            var states = services.GetRequiredService<IPayCodeStateRuleManager>();
            var occupations = services.GetRequiredService<ITippedOccupationManager>();
            var hires = services.GetRequiredService<INewHireReportingRuleManager>();

            Assert.False(await AcceptsAsync(states, """{ "Jurisdiction": "us-pa", "Category": "IncomeTax", "FormBoxes": ["W2:12D"], "Treatment": "Exempt" }"""));
            Assert.False(await AcceptsAsync(states, """{ "Jurisdiction": "US-AL", "Category": "IncomeTax", "FormBoxes": [] }"""));
            Assert.True(await AcceptsAsync(states, """{ "Jurisdiction": "US-AL", "Category": "IncomeTax", "FormBoxes": ["W2:12D"], "Treatment": "Taxed" }"""));
            Assert.False(await AcceptsAsync(occupations, """{ "Code": "102", "Title": "Servers" }"""));
            Assert.False(await AcceptsAsync(occupations, """{ "Code": "1A2", "Title": "Servers" }"""));
            Assert.True(await AcceptsAsync(occupations, """{ "Code": "811", "Title": "Drone pilots" }"""));
            Assert.False(await AcceptsAsync(hires, """{ "Jurisdiction": "US-CA", "FirstDay": "2028-01-01", "Days": 10 }"""));
            Assert.False(await AcceptsAsync(hires, """{ "Jurisdiction": "US-TX" }"""));
            Assert.True(await AcceptsAsync(hires, """{ "Jurisdiction": "US-TX", "Days": 20 }"""));
        });
    }

    [Fact]
    public async Task TheFileLayouts_AreRecords_ThatCanBeReadAndHaveTheirYears()
    {
        await using var harness = await PayRunTests.CreateHarnessAsync(services => services.AddPayrollFileLayoutsCore(), withShippedRecords: false);

        await harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IPayrollFileLayoutManager>();
            var added = 0;

            foreach (var recipe in PayrollFileLayoutMigrations.RecipeFileNames)
            {
                added += await CatalogRecipeSeeder.SeedAsync(manager, ShippedPayrollRules.Data(recipe[..^".recipe.json".Length], PayrollConstants.PayrollFileLayoutsRecipeStepName, "Layouts"), null);
            }

            Assert.Equal(51, added);
        });

        await harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IPayrollFileLayoutManager>();

            async Task<string> RefusedAsync(string json)
                => string.Join(" ", (await manager.ValidateAsync(await manager.NewAsync(JsonNode.Parse(json)))).Errors.Select(error => error.ErrorMessage));

            // A record keeps the recipe's id, so the recipe and Payroll tax updates find it again.
            Assert.Equal(
                ShippedPayrollRules.FileLayouts().Select(layout => layout.ItemId).Order(StringComparer.Ordinal),
                (await manager.ListAsync(TestContext.Current.CancellationToken)).Select(layout => layout.ItemId).Order(StringComparer.Ordinal));

            // The 1099-NEC layout is of 2025 alone: the next year's is a record beside it.
            Assert.NotNull(await manager.FindForAsync(PayrollFileLayoutFormat.ContractorForms, "US", 2025, TestContext.Current.CancellationToken));
            Assert.Null(await manager.FindForAsync(PayrollFileLayoutFormat.ContractorForms, "US", 2026, TestContext.Current.CancellationToken));

            const string limits = "\"MaximumForms\": 250, \"NameLength\": 40, \"PersonNameLength\": 20, \"AddressLength\": 35, \"CityLength\": 40";

            Assert.Empty(await RefusedAsync($$"""{ "Format": "ContractorForms", "File": "us", "Name": "IRS", "FirstYear": 2026, "Layout": { {{limits}}, "Columns": [{ "Name": "Payer", "Key": "payer.name1" }] } }"""));
            Assert.Contains("payer.fax", await RefusedAsync($$"""{ "Format": "ContractorForms", "File": "US", "Name": "IRS", "FirstYear": 2026, "Layout": { {{limits}}, "Columns": [{ "Name": "Fax", "Key": "payer.fax" }] } }"""), StringComparison.Ordinal);
            Assert.Contains("some of these years", await RefusedAsync("""{ "Format": "StateW2", "File": "US-OH", "Name": "Ohio", "FirstYear": 2027, "Layout": { "Code": "39", "Records": ["RS"] } }"""), StringComparison.Ordinal);
            Assert.Contains("isn't valid JSON", await RefusedAsync("""{ "Format": "StateW2", "File": "US-XX", "Name": "X" }"""), StringComparison.Ordinal);
            Assert.Contains("regular expression", await RefusedAsync("""{ "Format": "StateW2", "File": "US-XX", "Name": "X", "Layout": { "Code": "39", "Records": ["RS"], "Account": { "Pattern": "(" } } }"""), StringComparison.Ordinal);
            Assert.Contains("$.Record.", await RefusedAsync("""{ "Format": "StateW2", "File": "US-XX", "Name": "X", "Layout": { "Code": "39", "Record": ["RS"] } }"""), StringComparison.Ordinal);
            Assert.Contains("Reason", await RefusedAsync("""{ "Format": "StateW2", "File": "US-XX", "Name": "X", "Layout": { "Status": "Refused" } }"""), StringComparison.Ordinal);
            Assert.Contains("Level", await RefusedAsync("""{ "Format": "StateWages", "File": "US-XX", "Name": "X", "Layout": { "Kind": "csv", "Records": [{ "Code": "row" }] } }"""), StringComparison.Ordinal);
        });
    }

    [Theory]
    [InlineData("W2:12W", PayCodeClass.EmployerContribution, "US-CA", true)]
    [InlineData("W2:12D", PayCodeClass.EmployerContribution, "US-PA", false)]
    [InlineData("W2:12D", PayCodeClass.Memo, "US-PA", false)]
    [InlineData("W2:12D", PayCodeClass.Deduction, "US-PA", true)]
    public void WhatTheEmployerPutsIn_CountsOnlyWhereTheRuleSaysSo(string box, PayCodeClass payCodeClass, string state, bool applies)
        => Assert.Equal(applies, Code(box, payCodeClass).TreatmentKeys(ShippedPayrollRules.StateRules()).Contains($"IncomeTax@{state}"));

    [Fact]
    public void AStateRuleThatEnds_NoLongerCountsInThePayOrOnAForm()
    {
        var deferral = Code("W2:12D", PayCodeClass.Deduction);
        var wage = new PayCode { ItemId = "reg", Code = "REG", Class = PayCodeClass.Earning };
        var codes = new Dictionary<string, PayCode> { ["reg"] = wage, ["ret"] = deferral };
        var rules = ShippedPayrollRules.StateRules();

        rules.Single(rule => rule.Jurisdiction == "US-PA" && rule.FormBoxes.Contains("W2:12D")).LastDay = new DateOnly(2026, 12, 31);

        decimal Wages(DateOnly payDate)
            => PayrollFilingSums.Wages(
                [new PayStatement { PayDate = payDate, Lines = [new PayStatementLine { Type = PayLineType.Earning, PayCodeId = "reg", Amount = 1000 }, new PayStatementLine { Type = PayLineType.Deduction, PayCodeId = "ret", Amount = 100 }] }],
                codes,
                "IncomeTax@US-PA",
                rules);

        decimal? Request(DateOnly payDate)
        {
            return TaxesPayCalculationStep.RegularPerPeriod(
                new PayCalculationContext
                {
                    PayDate = payDate,
                    Codes = codes,
                    StateRules = rules,
                    History = [new PayStatement { PayDate = payDate, Lines = [new PayStatementLine { Type = PayLineType.Earning, PayCodeId = "reg", Amount = 1000 }, new PayStatementLine { Type = PayLineType.Deduction, PayCodeId = "ret", Amount = 100 }] }],
                },
                ["IncomeTax@US-PA"])["IncomeTax@US-PA"];
        }

        Assert.Equal((1000m, 900m), (Wages(new DateOnly(2026, 12, 31)), Wages(new DateOnly(2027, 1, 8))));
        Assert.Equal((1000m, 900m), (Request(new DateOnly(2026, 12, 31)), Request(new DateOnly(2027, 1, 8))));
    }

    [Fact]
    public void WithNoCountryRule_EveryReturnIsListed_AndAStateRuleThatChangesAppliesToTheHiresAfterIt()
    {
        var person = new StaffMember { HireDate = new DateOnly(2026, 1, 5) };
        StaffHistoryEntry[] history =
        [
            new() { Field = StaffHistoryFields.Status, From = "Active", To = "Terminated", ChangedUtc = new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc) },
            new() { Field = StaffHistoryFields.Status, From = "Terminated", To = "Active", ChangedUtc = new DateTime(2026, 6, 20, 12, 0, 0, DateTimeKind.Utc) },
        ];

        Assert.Single(UnitedStatesNewHires.FindHires(ShippedPayrollRules.NewHireRules(), person, history, DateOnly.FromDateTime));
        Assert.Equal(2, UnitedStatesNewHires.FindHires([], person, history, DateOnly.FromDateTime).Count);

        NewHireReportingRule[] rules = [new() { Jurisdiction = "US-CA", Days = 20, LastDay = new DateOnly(2026, 12, 31) }, new() { Jurisdiction = "US-CA", Days = 10, FirstDay = new DateOnly(2027, 1, 1) }];

        Assert.Equal(new DateOnly(2027, 1, 20), UnitedStatesNewHires.DueDate(rules, "US-CA", new DateOnly(2026, 12, 31)));
        Assert.Equal(new DateOnly(2027, 1, 11), UnitedStatesNewHires.DueDate(rules, "US-CA", new DateOnly(2027, 1, 1)));
    }

    [Fact]
    public void EveryOccupation_HasItsOwnCode_AndNamesARegisteredSource()
    {
        var occupations = ShippedPayrollRules.TippedOccupations();
        var sources = File.ReadAllText(Path.Combine(ShippedTaxRules.Root(), "tests", "fixtures", "tax", "sources.json"));

        Assert.Equal(72, occupations.Select(occupation => occupation.Code).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal("Wait staff", occupations.Single(occupation => occupation.Code == "102").Title);
        Assert.Contains(occupations, occupation => occupation.Code == "000");
        Assert.All(occupations, occupation => Assert.Contains($"\"id\": \"{occupation.Source}\"", sources, StringComparison.Ordinal));
    }

    private static PayCode Code(string box, PayCodeClass payCodeClass)
    {
        var code = new PayCode { ItemId = "ret", Code = "RET", Class = payCodeClass };
        var settings = PayrollPayCodeSettingsExtensions.DefaultsFor(code);

        settings.FormBoxes = [box];
        settings.TaxTreatment["IncomeTax"] = PayCodeTaxTreatment.Exempt;
        code.Put(settings);

        return code;
    }
}
