using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Expenses;
using CrestApps.OrchardCore.Expenses.Approvals;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Expenses;

/// <summary>
/// Expense currency and approval: an expense is converted at the rate of its own day, and a report with an expense
/// outside policy gets one more approval stage, by someone who may approve policy exceptions.
/// </summary>
public sealed class ExpenseOutputTests
{
    private const string Employee = "employee-1";

    [Fact]
    public async Task ForeignCurrency_OnExpenseDate()
    {
        await using var harness = await ExpensesTestHarness.CreateAsync(baseCurrency: "USD");
        var hotel = await harness.AddCategoryAsync("Lodging");
        harness.Rates[("EUR", new DateOnly(2026, 11, 3))] = 1.10m;
        harness.Rates[("EUR", new DateOnly(2026, 11, 20))] = 1.25m;

        var report = await harness.CreateReportAsync(Employee);

        Assert.Equal("USD", report.Currency);

        // Entered on the 20th, spent on the 3rd: the 3rd's rate.
        var saved = await harness.AddItemAsync(report.ItemId, Employee, new ExpenseItem { Date = new DateOnly(2026, 11, 3), CategoryId = hotel.ItemId, Merchant = "Hotel Lisboa", Amount = 200m, Currency = "eur" });

        Assert.True(saved.Succeeded, string.Join(" ", saved.Errors));

        var item = Assert.Single(saved.Report.Items);

        Assert.Equal("EUR", item.Currency);
        Assert.Equal(200m, item.Amount);
        Assert.Equal(1.10m, item.ExchangeRate);
        Assert.Equal(220m, item.ConvertedAmount);
        Assert.Equal(220m, saved.Report.Total);

        // A day without a rate is refused rather than guessed.
        var refused = await harness.AddItemAsync(report.ItemId, Employee, new ExpenseItem { Date = new DateOnly(2026, 11, 4), CategoryId = hotel.ItemId, Amount = 90m, Currency = "EUR" });

        Assert.False(refused.Succeeded);
        Assert.Contains(refused.Errors, error => error.Contains("EUR", StringComparison.Ordinal));
        Assert.Single((await harness.FindReportAsync(report.ItemId)).Items);
    }

    [Fact]
    public async Task PolicyException_AddsApprovalStage()
    {
        await using var harness = await ExpensesTestHarness.CreateAsync();
        var meals = await harness.AddCategoryAsync("Meals");
        await harness.AddPolicyAsync("Meals limit", policy => policy.LimitPerItem = 50m);

        var within = await SubmittedAsync(harness, meals, 30m, null);
        var outside = await SubmittedAsync(harness, meals, 80m, "Client dinner.");

        var plain = await RequestingAsync(harness, within);
        var exception = await RequestingAsync(harness, outside);

        Assert.Empty(plain.Errors);
        Assert.Empty(plain.Request.Stages);
        Assert.Contains(Employee, plain.Request.SubjectUserIds);

        Assert.Empty(exception.Errors);
        Assert.Equal(2, exception.Request.Stages.Count);
        Assert.Equal(ApproverRuleKinds.Role, exception.Request.Stages[0].Approvers.Single().Kind);
        var last = exception.Request.Stages[^1];
        var rule = Assert.Single(last.Approvers);
        Assert.Equal(ApproverRuleKinds.Permission, rule.Kind);
        Assert.Equal(ExpensesPermissions.ApproveExpensePolicyExceptions.Name, rule.Value);

        // A draft is never put up for approval.
        var draft = await harness.CreateReportAsync(Employee, "Draft");
        Assert.NotEmpty((await RequestingAsync(harness, draft)).Errors);
    }

    private static async Task<ExpenseReport> SubmittedAsync(ExpensesTestHarness harness, ExpenseCategory category, decimal amount, string justification)
    {
        var report = await harness.CreateReportAsync(Employee);

        Assert.True((await harness.AddItemAsync(report.ItemId, Employee, new ExpenseItem { Date = new DateOnly(2026, 11, 10), CategoryId = category.ItemId, Amount = amount, Currency = "USD", Justification = justification })).Succeeded);

        var submitted = await harness.RunAsync(service => service.SubmitAsync(report.ItemId, ExpensesTestHarness.User(Employee), TestContext.Current.CancellationToken));

        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));

        return submitted.Report;
    }

    private static Task<ApprovalRequestingContext> RequestingAsync(ExpensesTestHarness harness, ExpenseReport report)
        => harness.InScopeAsync(async services =>
        {
            var handler = ActivatorUtilities.CreateInstance<ExpenseReportApprovalTypeHandler>(services);
            var context = new ApprovalRequestingContext
            {
                Submission = new ApprovalSubmission { SubjectKind = ExpensesConstants.ApprovalTypes.ExpenseReport, SubjectId = report.ItemId },
                Request = new ApprovalRequest
                {
                    SubjectKind = ExpensesConstants.ApprovalTypes.ExpenseReport,
                    SubjectId = report.ItemId,
                    Approvers = [new ApproverRule { Kind = ApproverRuleKinds.Role, Value = "Finance" }],
                },
            };

            await handler.RequestingAsync(context, TestContext.Current.CancellationToken);

            return context;
        });
}
