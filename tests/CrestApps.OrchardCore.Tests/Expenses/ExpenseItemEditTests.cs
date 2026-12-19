using CrestApps.OrchardCore.Expenses;
using CrestApps.OrchardCore.Expenses.Controllers;
using CrestApps.OrchardCore.Expenses.Models;

namespace CrestApps.OrchardCore.Tests.Expenses;

/// <summary>
/// A saved expense of a draft report opens in the report's editor with every field the person can change, so an expense
/// outside policy is explained, not deleted and entered again: saving it changes the same expense, keeps its receipt and
/// lets the report be submitted.
/// </summary>
public sealed class ExpenseItemEditTests
{
    private const string Employee = "employee-1";

    [Fact]
    public async Task SavedExpense_OpenedInTheEditor_IsExplained_AndKeepsItsReceipt()
    {
        // Arrange: a meal over the limit, saved with its receipt and no reason.
        await using var harness = await ExpensesTestHarness.CreateAsync();
        var meals = await harness.AddCategoryAsync("Meals");
        await harness.AddPolicyAsync("Meals limit", policy =>
        {
            policy.CategoryId = meals.ItemId;
            policy.LimitPerItem = 50m;
        });

        var report = await harness.CreateReportAsync(Employee);
        var saved = Assert.Single((await harness.AddItemAsync(report.ItemId, Employee, new ExpenseItem
        {
            Date = new DateOnly(2026, 11, 20),
            CategoryId = meals.ItemId,
            Description = "Team dinner",
            Merchant = "Bistro",
            Amount = 80m,
            Currency = "USD",
            ReceiptAttachmentId = "receipt-1",
        })).Report.Items);

        // Act: the editor opens it, the person adds the reason, and the form is saved as the page posts it (no new
        // receipt).
        var editor = ExpenseReportsController.EditorOf(saved);
        editor.Justification = "Client dinner agreed with the account manager.";

        var changed = await harness.AddItemAsync(report.ItemId, Employee, new ExpenseItem
        {
            Id = editor.Id,
            Date = editor.Date,
            CategoryId = editor.CategoryId,
            Description = editor.Description,
            Merchant = editor.Merchant,
            Quantity = editor.Quantity,
            Amount = editor.Amount,
            Currency = editor.Currency,
            PaymentMethod = editor.PaymentMethod,
            Billable = editor.Billable,
            Justification = editor.Justification,
        });
        var submitted = await harness.RunAsync(service => service.SubmitAsync(report.ItemId, ExpensesTestHarness.User(Employee), TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal((saved.Id, saved.Date, saved.CategoryId, "Team dinner", "Bistro", 80m, "USD"), (editor.Id, editor.Date, editor.CategoryId, editor.Description, editor.Merchant, editor.Amount, editor.Currency));
        Assert.True(changed.Succeeded, string.Join(" ", changed.Errors));
        var item = Assert.Single(changed.Report.Items);
        Assert.Equal((saved.Id, "receipt-1", "Client dinner agreed with the account manager."), (item.Id, item.ReceiptAttachmentId, item.Justification));
        Assert.Contains(ExpensesConstants.PolicyFlags.OverItemLimit, item.PolicyFlags);
        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));
    }
}
