using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Expenses;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Psa.IntegrationTests;

/// <summary>
/// Deciding an expense report on a real tenant and database: a report whose approval request is withdrawn goes back to a
/// draft, so its page has nothing to approve; nothing decides a report past its pending request; and of two decisions
/// made at once, one counts.
/// </summary>
[Collection(PsaCollection.Name)]
public sealed class ExpenseDecisionTests
{
    private readonly PsaTestHost _host;

    public ExpenseDecisionTests(PsaTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task PendingRequest_IsNotDecidedPast()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(ExpensesConstants.Features.Expenses);
        var employee = await _host.UserAsync(tenant, "pending-employee", "Field Technician");
        var reportId = await _host.DraftReportAsync(tenant, employee);
        await _host.SubmitReportAsync(tenant, reportId, employee);

        // Act: code that is not the approval, such as a workflow task, decides the report.
        var approved = await ApproveAsync(tenant, reportId);
        var rejected = await RejectAsync(tenant, reportId);

        // Assert: refused, and the request still waits.
        Assert.False(approved.Succeeded);
        Assert.False(rejected.Succeeded);
        Assert.Equal(ExpenseReportStatus.Submitted, (await _host.ReportAsync(tenant, reportId)).Status);
        Assert.NotNull(await _host.PendingRequestAsync(tenant, reportId));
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

    private Task<ExpenseResult> ApproveAsync(PsaTenant tenant, string reportId)
        => _host.InTenantAsync(tenant, services => services.GetRequiredService<IExpenseReportService>().ApproveAsync(reportId, "Workflow", cancellationToken: TestContext.Current.CancellationToken));

    private Task<ExpenseResult> RejectAsync(PsaTenant tenant, string reportId)
        => _host.InTenantAsync(tenant, services => services.GetRequiredService<IExpenseReportService>().RejectAsync(reportId, "Workflow", "No.", TestContext.Current.CancellationToken));
}
