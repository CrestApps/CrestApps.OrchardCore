using System.Text.Encodings.Web;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Expenses;
using CrestApps.OrchardCore.Expenses.Approvals;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;
using CrestApps.OrchardCore.Expenses.Workflows;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Tests.Expenses;

/// <summary>
/// Who decides a submitted expense report, and once: a decision reads the report again under its lock, so it never
/// overwrites one made since the report was read, and nothing but the approval decides a report whose request is pending.
/// </summary>
public sealed class ExpenseReportDecisionTests
{
    private const string Employee = "employee-1";

    [Fact]
    public async Task Approve_AfterTheReportWasRejectedMeanwhile_IsRefused_AndTheRejectionStands()
    {
        // Arrange
        await using var harness = await ExpensesTestHarness.CreateAsync();
        var report = await SubmittedAsync(harness);

        // Act: this unit of work reads the report, another rejects it, then this one approves it.
        var approved = await harness.InScopeAsync(async services =>
        {
            var service = services.GetRequiredService<IExpenseReportService>();

            Assert.Equal(ExpenseReportStatus.Submitted, (await service.FindAsync(report.ItemId, TestContext.Current.CancellationToken)).Status);
            Assert.True((await harness.RunAsync(other => other.RejectAsync(report.ItemId, "first", "Not agreed.", TestContext.Current.CancellationToken))).Succeeded);

            return await service.ApproveAsync(report.ItemId, "second", cancellationToken: TestContext.Current.CancellationToken);
        });
        var stored = await harness.FindReportAsync(report.ItemId);

        // Assert
        Assert.False(approved.Succeeded);
        Assert.Equal((ExpenseReportStatus.Rejected, "first", "Not agreed."), (stored.Status, stored.DecidedBy, stored.RejectionReason));
    }

    [Fact]
    public async Task WorkflowTasks_WhileARequestIsPending_AreRefused_AndDecideNothing()
    {
        // Arrange
        var pending = true;
        var requests = new Mock<IApprovalRequestManager>();
        requests
            .Setup(manager => manager.FindPendingAsync(ExpensesConstants.ApprovalTypes.ExpenseReport, It.IsAny<string>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => pending ? new ApprovalRequest { ItemId = "request-1", Status = ApprovalStatus.Pending } : null);
        await using var harness = await ExpensesTestHarness.CreateAsync(configureServices: services => services.AddSingleton(requests.Object));
        var report = await SubmittedAsync(harness);

        // Act
        var approve = await ExecuteAsync(harness, (service, expressions) => new ApproveExpenseReportTask(service, expressions, new PassThroughStringLocalizer<ApproveExpenseReportTask>()) { Report = report.ItemId });
        var reject = await ExecuteAsync(harness, (service, expressions) => new RejectExpenseReportTask(service, expressions, new PassThroughStringLocalizer<RejectExpenseReportTask>()) { Report = report.ItemId, Reason = "No." });
        var stored = await harness.FindReportAsync(report.ItemId);

        // Assert
        Assert.Equal(["Refused"], approve.Outcomes);
        Assert.Equal(["Refused"], reject.Outcomes);
        Assert.Contains("Approvals", approve.LastResult, StringComparison.Ordinal);
        Assert.Equal(ExpenseReportStatus.Submitted, stored.Status);

        // Once the request is decided or there is none, the task decides.
        pending = false;
        var decided = await ExecuteAsync(harness, (service, expressions) => new ApproveExpenseReportTask(service, expressions, new PassThroughStringLocalizer<ApproveExpenseReportTask>()) { Report = report.ItemId });

        Assert.Equal(["Done"], decided.Outcomes);
        Assert.Equal(ExpenseReportStatus.Approved, (await harness.FindReportAsync(report.ItemId)).Status);
    }

    private static async Task<(string[] Outcomes, string LastResult)> ExecuteAsync(ExpensesTestHarness harness, Func<IExpenseReportService, IWorkflowExpressionEvaluator, global::OrchardCore.Workflows.Activities.IActivity> create)
    {
        var expressions = new Mock<IWorkflowExpressionEvaluator>();
        expressions
            .Setup(evaluator => evaluator.EvaluateAsync(It.IsAny<WorkflowExpression<string>>(), It.IsAny<WorkflowExecutionContext>(), It.IsAny<TextEncoder>()))
            .ReturnsAsync((WorkflowExpression<string> expression, WorkflowExecutionContext _, TextEncoder _) => expression.Expression);
        var context = new WorkflowExecutionContext(new WorkflowType { WorkflowTypeId = "t1" }, new Workflow { WorkflowId = "w1" }, new Dictionary<string, object>(), new Dictionary<string, object>(), new Dictionary<string, object>(), [], null, []);
        var result = await harness.InScopeAsync(services => create(services.GetRequiredService<IExpenseReportService>(), expressions.Object).ExecuteAsync(context, null));

        return ([.. result.Outcomes], context.LastResult as string);
    }

    private static async Task<ExpenseReport> SubmittedAsync(ExpensesTestHarness harness)
    {
        var category = await harness.AddCategoryAsync("Travel");
        var report = await harness.CreateReportAsync(Employee);

        Assert.True((await harness.AddItemAsync(report.ItemId, Employee, new ExpenseItem { Date = new DateOnly(2026, 11, 10), CategoryId = category.ItemId, Amount = 20m, Currency = "USD" })).Succeeded);

        var submitted = await harness.RunAsync(service => service.SubmitAsync(report.ItemId, ExpensesTestHarness.User(Employee), TestContext.Current.CancellationToken));

        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));

        return submitted.Report;
    }
}
