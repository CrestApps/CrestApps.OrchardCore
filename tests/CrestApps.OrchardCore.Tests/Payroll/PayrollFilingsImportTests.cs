using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Deployments;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Recipes.Models;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// Importing tax deposits and filings: one filing of a form and period, of an employer the site has, and a deposit of
/// before days to come were refused.
/// </summary>
public sealed class PayrollFilingsImportTests
{
    [Fact]
    public async Task AFiling_IsNeverImportedTwiceForAPeriod()
    {
        await using var harness = await PayRunTests.CreateHarnessAsync(services => services.AddPayrollFilingsCore());
        var setup = await PayRunTests.SetUpAsync(harness);
        var filed = await harness.RunAsync(async services =>
        {
            var filings = services.GetRequiredService<IPayrollFilingManager>();
            var filing = await filings.NewAsync();

            filing.EmployerId = setup.EmployerId;
            filing.Form = UnitedStatesTaxForms.Form941;
            filing.Year = 2026;
            filing.Quarter = 4;
            filing.Status = PayrollFilingStatus.Filed;
            filing.Boxes["2"] = 7500;
            await filings.CreateAsync(filing);

            return CatalogDeploymentSerializer.Export(filing);
        });

        // Without an id it is the filing of its form and period.
        var withoutId = filed.DeepClone().AsObject();

        withoutId.Remove(nameof(PayrollFiling.ItemId));
        Assert.Empty(await ImportAsync<PayrollFilingsRecipeStep>(harness, PayrollConstants.FilingsRecipeStepName, PayrollFilingsRecipeStep.EntriesName, withoutId));

        // Under another id it is a second one.
        var second = filed.DeepClone().AsObject();

        second[nameof(PayrollFiling.ItemId)] = CrestApps.Core.UniqueId.GenerateId();
        Assert.Contains("under another id", Assert.Single(await ImportAsync<PayrollFilingsRecipeStep>(harness, PayrollConstants.FilingsRecipeStepName, PayrollFilingsRecipeStep.EntriesName, second)), StringComparison.Ordinal);

        var kept = Assert.Single(await harness.RunAsync(async services => (await services.GetRequiredService<IPayrollFilingManager>().ListByEmployersAsync([setup.EmployerId])).ToList(), commit: false));

        Assert.Equal((filed[nameof(PayrollFiling.ItemId)]!.GetValue<string>(), PayrollFilingStatus.Filed, 7500m), (kept.ItemId, kept.Status, kept.Boxes["2"]));

        // One that amends it is not.
        second[nameof(PayrollFiling.AmendsId)] = kept.ItemId;
        second[nameof(PayrollFiling.Status)] = nameof(PayrollFilingStatus.Draft);
        Assert.Empty(await ImportAsync<PayrollFilingsRecipeStep>(harness, PayrollConstants.FilingsRecipeStepName, PayrollFilingsRecipeStep.EntriesName, second));

        // And so is another amendment of it, but it can't become a second filing by dropping what it amends, nor can a
        // filing of another period be moved there.
        var third = second.DeepClone().AsObject();

        third[nameof(PayrollFiling.ItemId)] = CrestApps.Core.UniqueId.GenerateId();
        Assert.Empty(await ImportAsync<PayrollFilingsRecipeStep>(harness, PayrollConstants.FilingsRecipeStepName, PayrollFilingsRecipeStep.EntriesName, third));

        third[nameof(PayrollFiling.AmendsId)] = null;
        Assert.Contains("under another id", Assert.Single(await ImportAsync<PayrollFilingsRecipeStep>(harness, PayrollConstants.FilingsRecipeStepName, PayrollFilingsRecipeStep.EntriesName, third)), StringComparison.Ordinal);

        var moved = filed.DeepClone().AsObject();

        moved[nameof(PayrollFiling.ItemId)] = CrestApps.Core.UniqueId.GenerateId();
        moved[nameof(PayrollFiling.Status)] = nameof(PayrollFilingStatus.Draft);
        moved[nameof(PayrollFiling.Quarter)] = 3;
        Assert.Empty(await ImportAsync<PayrollFilingsRecipeStep>(harness, PayrollConstants.FilingsRecipeStepName, PayrollFilingsRecipeStep.EntriesName, moved));

        moved[nameof(PayrollFiling.Quarter)] = 4;
        Assert.Contains("under another id", Assert.Single(await ImportAsync<PayrollFilingsRecipeStep>(harness, PayrollConstants.FilingsRecipeStepName, PayrollFilingsRecipeStep.EntriesName, moved)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFilingOrADepositOfAnUnknownEmployer_IsRefused()
    {
        await using var harness = await PayRunTests.CreateHarnessAsync(services => services.AddPayrollFilingsCore());
        var filing = JsonNode.Parse("""{ "EmployerId": "nobody", "Form": "US-941", "Year": 2026, "Quarter": 4 }""")!.AsObject();
        var deposit = JsonNode.Parse("""{ "EmployerId": "nobody", "Jurisdiction": "US", "PeriodStart": "2026-09-01", "PeriodEnd": "2026-09-30", "Amount": 10, "PaidOn": "2026-10-15" }""")!.AsObject();

        Assert.Contains("(nobody)", Assert.Single(await ImportAsync<PayrollFilingsRecipeStep>(harness, PayrollConstants.FilingsRecipeStepName, PayrollFilingsRecipeStep.EntriesName, filing)), StringComparison.Ordinal);
        Assert.Contains("(nobody)", Assert.Single(await ImportAsync<TaxDepositsRecipeStep>(harness, PayrollConstants.TaxDepositsRecipeStepName, TaxDepositsRecipeStep.EntriesName, deposit)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADepositOnADayToCome_IsRefused_UnlessItWasRecordedBeforeAndKeepsItsDay()
    {
        await using var harness = await PayRunTests.CreateHarnessAsync(services => services.AddPayrollFilingsCore());

        var (kept, moved) = await harness.RunAsync(async services =>
        {
            var deposits = services.GetRequiredService<ITaxDepositManager>();
            var deposit = await deposits.NewAsync();

            deposit.EmployerId = "contoso";
            deposit.Jurisdiction = "US";
            deposit.PeriodStart = new DateOnly(2026, 11, 1);
            deposit.PeriodEnd = new DateOnly(2026, 11, 30);
            deposit.Amount = 10;
            deposit.PaidOn = new DateOnly(2999, 1, 1);

            await deposits.UpdateAsync(deposit, new JsonObject { [nameof(TaxDeposit.PaidOn)] = "2999-01-01" });

            var same = await deposits.ValidateAsync(deposit);

            await deposits.UpdateAsync(deposit, new JsonObject { [nameof(TaxDeposit.PaidOn)] = "2999-01-02" });

            return (same.Succeeded, (await deposits.ValidateAsync(deposit)).Succeeded);
        }, commit: false);

        Assert.Equal((true, false), (kept, moved));
    }

    private static Task<IReadOnlyList<string>> ImportAsync<TStep>(CalendarTestHarness harness, string name, string entriesName, JsonObject entry)
        where TStep : global::OrchardCore.Recipes.Services.IRecipeStepHandler
        => harness.RunAsync<IReadOnlyList<string>>(async services =>
        {
            var context = new RecipeExecutionContext { Name = name, Step = new JsonObject { ["name"] = name, [entriesName] = new JsonArray(entry.DeepClone()) } };

            await ActivatorUtilities.CreateInstance<TStep>(services).ExecuteAsync(context);

            return [.. context.Errors];
        });
}
