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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Withdraw_ReturnsTheReportToADraft_WhichNobodyDecides(bool versioned)
    {
        // Arrange
        await using var harness = await ExpensesTestHarness.CreateAsync();
        var report = await SubmittedAsync(harness);

        // A site stores a report to the whole second, while the submission may still hold the time as the clock gave it. A
        // request made without a version is about the submission that waits.
        DateTime? submitted = versioned ? report.SubmittedUtc.Value.AddTicks(1234567) : null;

        // Act
        var withdrawn = await harness.RunAsync(service => service.WithdrawAsync(report.ItemId, submitted, TestContext.Current.CancellationToken));
        var approved = await harness.RunAsync(service => service.ApproveAsync(report.ItemId, "approver", cancellationToken: TestContext.Current.CancellationToken));
        var stored = await harness.FindReportAsync(report.ItemId);

        // Assert
        Assert.True(withdrawn.Succeeded, string.Join(" ", withdrawn.Errors));
        Assert.False(approved.Succeeded);
        Assert.Equal((ExpenseReportStatus.Draft, null), (stored.Status, stored.SubmittedUtc));
    }

    [Fact]
    public async Task Withdraw_OfAnOlderSubmission_OrOfADecidedReport_ChangesNothing()
    {
        // Arrange
        await using var harness = await ExpensesTestHarness.CreateAsync();
        var report = await SubmittedAsync(harness);
        var submitted = report.SubmittedUtc.Value;

        // Act: a request about an older submission is canceled when a newer one replaces it.
        var older = await harness.RunAsync(service => service.WithdrawAsync(report.ItemId, submitted.AddSeconds(-1), TestContext.Current.CancellationToken));
        var waiting = await harness.FindReportAsync(report.ItemId);

        // And a request still open when its report was decided is canceled after the decision.
        Assert.True((await harness.RunAsync(service => service.ApproveAsync(report.ItemId, "approver", cancellationToken: TestContext.Current.CancellationToken))).Succeeded);
        var decided = await harness.RunAsync(service => service.WithdrawAsync(report.ItemId, submitted, TestContext.Current.CancellationToken));

        // Assert
        Assert.False(older.Succeeded);
        Assert.Equal((ExpenseReportStatus.Submitted, submitted), (waiting.Status, waiting.SubmittedUtc));
        Assert.False(decided.Succeeded);
        Assert.Equal(ExpenseReportStatus.Approved, (await harness.FindReportAsync(report.ItemId)).Status);
    }

    [Fact]
    public async Task Withdraw_WhileARequestIsPending_ChangesNothing()
    {
        // Arrange: the request that is pending now is about this submission, so its withdrawal wasn't saved.
        var requests = new Mock<IApprovalRequestManager>();
        requests
            .Setup(manager => manager.FindPendingAsync(ExpensesConstants.ApprovalTypes.ExpenseReport, It.IsAny<string>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ApprovalRequest { ItemId = "request-1", Status = ApprovalStatus.Pending });
        await using var harness = await ExpensesTestHarness.CreateAsync(configureServices: services => services.AddSingleton(requests.Object));
        var report = await SubmittedAsync(harness);

        // Act
        var withdrawn = await harness.RunAsync(service => service.WithdrawAsync(report.ItemId, report.SubmittedUtc.Value, TestContext.Current.CancellationToken));

        // Assert
        Assert.False(withdrawn.Succeeded);
        Assert.Equal(ExpenseReportStatus.Submitted, (await harness.FindReportAsync(report.ItemId)).Status);
    }

    [Fact]
    public void RequestVersion_IsTheSubmission_ToTheSecond()
    {
        // The report as it was submitted and as it is stored, to the whole second, are one version.
        var submitted = new DateTime(2026, 12, 27, 18, 30, 15, DateTimeKind.Utc);
        var version = ExpenseReportApprovalTypeHandler.VersionOf(new ExpenseReport { SubmittedUtc = submitted.AddTicks(1234567) });

        Assert.Equal(submitted, ExpenseReportApprovalTypeHandler.ParseVersion(version));
        Assert.Equal(version, ExpenseReportApprovalTypeHandler.VersionOf(new ExpenseReport { SubmittedUtc = submitted }));
        Assert.Null(ExpenseReportApprovalTypeHandler.VersionOf(new ExpenseReport()));
        Assert.Null(ExpenseReportApprovalTypeHandler.ParseVersion(null));
        Assert.Null(ExpenseReportApprovalTypeHandler.ParseVersion("draft"));
        Assert.Null(ExpenseReportApprovalTypeHandler.ParseVersion("9223372036854775807"));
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
