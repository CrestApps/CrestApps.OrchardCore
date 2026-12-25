using CrestApps.OrchardCore.Expenses;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Expenses;

/// <summary>
/// Expense reports: policy findings need a reason before they can be submitted, receipts are only for those who may see
/// the report, mileage is priced from the rate in force and a second identical expense is flagged.
/// </summary>
public sealed class ExpenseReportTests
{
    private const string Employee = "employee-1";
    private const string Colleague = "employee-2";
    private const string Approver = "approver-1";

    [Fact]
    public async Task Policy_RequiresJustification()
    {
        await using var harness = await ExpensesTestHarness.CreateAsync();
        var meals = await harness.AddCategoryAsync("Meals");
        await harness.AddPolicyAsync("Meals limit", policy =>
        {
            policy.CategoryId = meals.ItemId;
            policy.LimitPerItem = 50m;
        });

        var report = await harness.CreateReportAsync(Employee);
        var saved = await harness.AddItemAsync(report.ItemId, Employee, new ExpenseItem
        {
            Date = new DateOnly(2026, 11, 20),
            CategoryId = meals.ItemId,
            Description = "Team dinner",
            Merchant = "Bistro",
            Amount = 80m,
            Currency = "USD",
        });

        Assert.True(saved.Succeeded, string.Join(" ", saved.Errors));
        Assert.Contains(ExpensesConstants.PolicyFlags.OverItemLimit, Assert.Single(saved.Report.Items).PolicyFlags);
        Assert.True(saved.Report.HasPolicyExceptions);

        // Outside policy without a reason: refused, and the report stays a draft.
        var refused = await harness.RunAsync(service => service.SubmitAsync(report.ItemId, ExpensesTestHarness.User(Employee), TestContext.Current.CancellationToken));

        Assert.False(refused.Succeeded);
        Assert.Contains(refused.Errors, error => error.Contains("outside policy", StringComparison.Ordinal));
        Assert.Equal(ExpenseReportStatus.Draft, (await harness.FindReportAsync(report.ItemId)).Status);

        // With the reason the approver reads, it goes through and keeps the finding.
        var item = Assert.Single((await harness.FindReportAsync(report.ItemId)).Items);
        item.Justification = "Client dinner agreed with the account manager.";
        Assert.True((await harness.AddItemAsync(report.ItemId, Employee, item)).Succeeded);

        var submitted = await harness.RunAsync(service => service.SubmitAsync(report.ItemId, ExpensesTestHarness.User(Employee), TestContext.Current.CancellationToken));

        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));

        var stored = await harness.FindReportAsync(report.ItemId);

        Assert.Equal(ExpenseReportStatus.Submitted, stored.Status);
        Assert.Equal(ExpensesTestHarness.Now, stored.SubmittedUtc);
        Assert.Contains(ExpensesConstants.PolicyFlags.OverItemLimit, Assert.Single(stored.Items).PolicyFlags);
    }

    [Fact]
    public async Task Receipt_AccessDeniedToOthers()
    {
        await using var harness = await ExpensesTestHarness.CreateAsync();
        harness.Grant(Employee, ExpensesPermissions.SubmitExpenses);
        harness.Grant(Colleague, ExpensesPermissions.SubmitExpenses);
        harness.Grant(Approver, ExpensesPermissions.SubmitExpenses, ExpensesPermissions.ViewAllExpenses, ExpensesPermissions.ApproveExpenses);

        var report = await harness.CreateReportAsync(Employee);
        var owner = new RecordRef(ExpensesConstants.RecordKinds.ExpenseReport, report.ItemId);

        var access = await harness.InScopeAsync(services => Task.FromResult(ActivatorUtilities.CreateInstance<global::CrestApps.OrchardCore.Expenses.Services.ExpenseReceiptAccess>(services)));
        var cancellationToken = TestContext.Current.CancellationToken;

        async Task<(bool View, bool Manage)> CheckAsync(string userId)
            => await harness.InScopeAsync(async services =>
            {
                var provider = ActivatorUtilities.CreateInstance<global::CrestApps.OrchardCore.Expenses.Services.ExpenseReceiptAccess>(services);
                var user = ExpensesTestHarness.User(userId);

                return (await provider.CanViewAsync(user, owner, cancellationToken), await provider.CanManageAsync(user, owner, cancellationToken));
            });

        Assert.Equal(ExpensesConstants.RecordKinds.ExpenseReport, access.OwnerKind);

        // The person opens and changes the receipts of their draft.
        Assert.Equal((true, true), await CheckAsync(Employee));

        // A colleague who files expenses too sees nothing of it.
        Assert.Equal((false, false), await CheckAsync(Colleague));

        // Whoever approves expenses opens it, but never changes another person's receipts.
        Assert.Equal((true, false), await CheckAsync(Approver));

        // An anonymous visitor, or a report that doesn't exist, gets nothing.
        Assert.Equal((false, false), await CheckAsync("someone-else"));
        Assert.False(await harness.InScopeAsync(services => ActivatorUtilities.CreateInstance<global::CrestApps.OrchardCore.Expenses.Services.ExpenseReceiptAccess>(services)
            .CanViewAsync(ExpensesTestHarness.User(Approver), new RecordRef(ExpensesConstants.RecordKinds.ExpenseReport, "missing"), cancellationToken)));
    }

    [Fact]
    public async Task Mileage_PricedFromRateInForce_AndDuplicateFlagged()
    {
        await using var harness = await ExpensesTestHarness.CreateAsync();
        var mileage = await harness.AddCategoryAsync("Mileage", category => category.Kind = ExpenseCategoryKind.Mileage);
        var taxi = await harness.AddCategoryAsync("Taxi");
        await harness.AddMileageRateAsync("2025", rate =>
        {
            rate.EffectiveFrom = new DateOnly(2025, 1, 1);
            rate.RatePerUnit = 0.50m;
            rate.Currency = "USD";
        });
        await harness.AddMileageRateAsync("2026", rate =>
        {
            rate.EffectiveFrom = new DateOnly(2026, 1, 1);
            rate.RatePerUnit = 0.70m;
            rate.Currency = "USD";
        });

        var report = await harness.CreateReportAsync(Employee);
        var trip = await harness.AddItemAsync(report.ItemId, Employee, new ExpenseItem { Date = new DateOnly(2026, 11, 3), CategoryId = mileage.ItemId, Description = "Site visit", Quantity = 100m });

        Assert.True(trip.Succeeded, string.Join(" ", trip.Errors));
        Assert.Equal(70m, Assert.Single(trip.Report.Items).Amount);

        await harness.AddItemAsync(report.ItemId, Employee, new ExpenseItem { Date = new DateOnly(2026, 11, 4), CategoryId = taxi.ItemId, Merchant = "City Cabs", Amount = 24.5m, Currency = "USD" });

        var other = await harness.CreateReportAsync(Employee, "Second trip");
        var again = await harness.AddItemAsync(other.ItemId, Employee, new ExpenseItem { Date = new DateOnly(2026, 11, 5), CategoryId = taxi.ItemId, Merchant = " city cabs ", Amount = 24.5m, Currency = "USD" });

        Assert.True(again.Succeeded, string.Join(" ", again.Errors));
        Assert.StartsWith(report.ItemId + ":", Assert.Single(again.Report.Items).PossibleDuplicateOf, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Mileage_InYen_ConvertedToDinars_RoundsToEachCurrency()
    {
        // Arrange: a report in Kuwaiti dinars (three decimals); mileage at 13.7 yen (no decimals) a kilometre; one yen
        // is worth 0.00207 dinars on the day.
        await using var harness = await ExpensesTestHarness.CreateAsync("KWD");
        var mileage = await harness.AddCategoryAsync("Mileage", category => category.Kind = ExpenseCategoryKind.Mileage);
        await harness.AddMileageRateAsync("2026", rate =>
        {
            rate.EffectiveFrom = new DateOnly(2026, 1, 1);
            rate.RatePerUnit = 13.7m;
            rate.Currency = "JPY";
        });
        harness.Rates[("JPY", new DateOnly(2026, 11, 3))] = 0.00207m;
        var report = await harness.CreateReportAsync(Employee);

        // Act: 10.15 km is 139.055 yen.
        var trip = await harness.AddItemAsync(report.ItemId, Employee, new ExpenseItem { Date = new DateOnly(2026, 11, 3), CategoryId = mileage.ItemId, Description = "Site visit", Quantity = 10.15m });

        // Assert: 139 yen, which is 0.28773 dinars, kept to the fils.
        Assert.True(trip.Succeeded, string.Join(" ", trip.Errors));
        var item = Assert.Single(trip.Report.Items);
        Assert.Equal(("JPY", 139m, "KWD", 0.288m), (item.Currency, item.Amount, trip.Report.Currency, item.ConvertedAmount));
    }
}
