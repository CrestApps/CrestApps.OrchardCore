using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Expenses;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// Deciding an expense report on a real tenant and database: a report whose approval request is withdrawn goes back to a
/// draft, so its page has nothing to approve; nothing decides a report past its pending request; and of two decisions
/// made at once, one counts.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class ExpenseDecisionTests
{
    private readonly ProfessionalServicesTestHost _host;

    public ExpenseDecisionTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task WithdrawnRequest_LeavesNothingToApprove_AndTheReportIsSubmittedAgain()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(ExpensesConstants.Features.Expenses);
        var employee = await _host.UserAsync(tenant, "withdraw-employee", "Field Technician");
        var finance = await _host.UserAsync(tenant, "withdraw-finance", "Finance");
        var reportId = await _host.DraftReportAsync(tenant, employee);
        await _host.SubmitReportAsync(tenant, reportId, employee);
        var request = await _host.PendingRequestAsync(tenant, reportId);
        Assert.NotNull(request);

        // Act: the request is withdrawn, then someone who approves expenses decides the report past it.
        var withdrawn = await _host.InTenantAsync(tenant, async services =>
        {
            var pending = await services.GetRequiredService<IApprovalRequestManager>().FindByIdAsync(request.ItemId, TestContext.Current.CancellationToken);

            return await services.GetRequiredService<IApprovalService>().CancelAsync(pending, "A receipt is missing.", TestContext.Current.CancellationToken);
        });
        var draft = await _host.ReportAsync(tenant, reportId);
        var approved = await ApproveAsync(tenant, reportId);
        var after = await _host.ReportAsync(tenant, reportId);

        // Assert
        Assert.True(withdrawn);
        Assert.Equal(ExpenseReportStatus.Draft, draft.Status);
        Assert.Null(draft.SubmittedUtc);
        Assert.False(approved.Succeeded);
        Assert.Equal(ExpenseReportStatus.Draft, after.Status);

        // Submitted again, it asks for a new approval, which decides it.
        await _host.SubmitReportAsync(tenant, reportId, employee);
        var second = await _host.PendingRequestAsync(tenant, reportId);

        Assert.NotNull(second);
        Assert.NotEqual(request.ItemId, second.ItemId);

        var decided = await _host.InTenantAsync(tenant, async services =>
        {
            var pending = await services.GetRequiredService<IApprovalRequestManager>().FindByIdAsync(second.ItemId, TestContext.Current.CancellationToken);

            return await services.GetRequiredService<IApprovalService>().DecideAsync(pending, await ExpenseReportFixtureData.PrincipalAsync(services, finance), ApprovalDecisionKind.Approve, "Fine.", TestContext.Current.CancellationToken);
        });

        Assert.True(decided.Succeeded, string.Join(" ", decided.Errors));
        Assert.Equal(ExpenseReportStatus.Approved, (await _host.ReportAsync(tenant, reportId)).Status);
    }

    [Fact]
    public async Task PendingRequest_IsNotDecidedPast()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(ExpensesConstants.Features.Expenses);
        var employee = await _host.UserAsync(tenant, "pending-employee", "Field Technician");
        var reportId = await _host.DraftReportAsync(tenant, employee);
        await _host.SubmitReportAsync(tenant, reportId, employee);
        var request = await _host.PendingRequestAsync(tenant, reportId);

        // Act: code that is not the approval, such as a workflow task, decides the report.
        var approved = await ApproveAsync(tenant, reportId);
        var rejected = await RejectAsync(tenant, reportId);

        // Assert: refused, and the request still waits.
        Assert.False(approved.Succeeded);
        Assert.False(rejected.Succeeded);
        Assert.Equal(ExpenseReportStatus.Submitted, (await _host.ReportAsync(tenant, reportId)).Status);
        Assert.Equal(request.ItemId, (await _host.PendingRequestAsync(tenant, reportId))?.ItemId);
    }

    [Fact]
    public async Task AskingAgainWithoutAVersion_KeepsTheRequestThatWaits()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(ExpensesConstants.Features.Expenses);
        var employee = await _host.UserAsync(tenant, "again-employee", "Field Technician");
        var reportId = await _host.DraftReportAsync(tenant, employee);
        await _host.SubmitReportAsync(tenant, reportId, employee);
        var request = await _host.PendingRequestAsync(tenant, reportId);

        // Act: a workflow's Request approval task names the report, and no version of it.
        var asked = await _host.InTenantAsync(tenant, async services => await services.GetRequiredService<IApprovalService>().RequestAsync(
            new ApprovalSubmission { SubjectKind = ExpensesConstants.ApprovalTypes.ExpenseReport, SubjectId = reportId, Title = "Asked by a workflow" },
            await ExpenseReportFixtureData.PrincipalAsync(services, employee),
            TestContext.Current.CancellationToken));

        // Assert: the same request still waits, and so does the report.
        Assert.True(asked.Succeeded, string.Join(" ", asked.Errors));
        Assert.Equal(request.ItemId, asked.Request.ItemId);
        Assert.Equal(request.ItemId, (await _host.PendingRequestAsync(tenant, reportId))?.ItemId);
        Assert.Equal(ExpenseReportStatus.Submitted, (await _host.ReportAsync(tenant, reportId)).Status);
    }

    [Fact]
    public async Task ApproveAndRejectAtOnce_LeaveOneResult()
    {
        // Arrange: no approval policy, so the report is decided on its page.
        var tenant = await _host.CreateTenantAsync(ExpensesConstants.Features.Expenses);
        await _host.DecideOnThePageAsync(tenant);
        var employee = await _host.UserAsync(tenant, "race-employee", "Field Technician");

        for (var round = 0; round < 5; round++)
        {
            var reportId = await _host.DraftReportAsync(tenant, employee);
            await _host.SubmitReportAsync(tenant, reportId, employee);

            // Act: two units of work read the submitted report, as the page does, then decide it at once.
            var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var ready = new CountdownEvent(2);
            var approve = Task.Run(() => DecideAtOnceAsync(service => service.ApproveAsync(reportId, "Approver", cancellationToken: TestContext.Current.CancellationToken)), TestContext.Current.CancellationToken);
            var reject = Task.Run(() => DecideAtOnceAsync(service => service.RejectAsync(reportId, "Rejecter", "Not agreed.", TestContext.Current.CancellationToken)), TestContext.Current.CancellationToken);

            Assert.True(ready.Wait(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken));
            barrier.SetResult();

            var results = await Task.WhenAll(approve, reject);
            var report = await _host.ReportAsync(tenant, reportId);

            // Assert: one decision is taken, the other is told, and the report holds the one taken.
            Assert.Single(results, result => result.Succeeded);
            Assert.Equal(results[0].Succeeded ? (ExpenseReportStatus.Approved, "Approver") : (ExpenseReportStatus.Rejected, "Rejecter"), (report.Status, report.DecidedBy));

            Task<ExpenseResult> DecideAtOnceAsync(Func<IExpenseReportService, Task<ExpenseResult>> decide)
                => _host.InTenantAsync(tenant, async services =>
                {
                    var service = services.GetRequiredService<IExpenseReportService>();
                    var read = await service.FindAsync(reportId, TestContext.Current.CancellationToken);
                    Assert.Equal(ExpenseReportStatus.Submitted, read.Status);

                    ready.Signal();
                    await barrier.Task;

                    return await decide(service);
                });
        }
    }

    private Task<ExpenseResult> ApproveAsync(TestTenant tenant, string reportId)
        => _host.InTenantAsync(tenant, services => services.GetRequiredService<IExpenseReportService>().ApproveAsync(reportId, "Workflow", cancellationToken: TestContext.Current.CancellationToken));

    private Task<ExpenseResult> RejectAsync(TestTenant tenant, string reportId)
        => _host.InTenantAsync(tenant, services => services.GetRequiredService<IExpenseReportService>().RejectAsync(reportId, "Workflow", "No.", TestContext.Current.CancellationToken));
}
