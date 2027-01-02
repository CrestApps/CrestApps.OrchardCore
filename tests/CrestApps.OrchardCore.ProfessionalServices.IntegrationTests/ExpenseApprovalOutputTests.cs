using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Expenses;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// Expense approval outputs on a real tenant: approving a report with mixed expenses (some
/// billable, some paid on the company card, one rejected) makes one billable item per approved billable expense, one
/// project cost per approved project expense and one reimbursement for what was paid personally; hearing the approval
/// again, or billing the report again, makes nothing more, and payroll takes the reimbursement once.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class ExpenseApprovalOutputTests
{
    private const string Employee = "expense-user-1";
    private const string AccountId = "acc-expenses";
    private const string ProjectId = "prj-expenses";

    private readonly ProfessionalServicesTestHost _host;

    public ExpenseApprovalOutputTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task Approve_Mixed_OutputsOnce()
    {
        // Arrange: a person on staff, a category, and a submitted report with four expenses. The Professional Services recipe's policy wants
        // a receipt above 25, so those without one carry a reason.
        var tenant = await _host.CreateTenantAsync(ExpensesConstants.Features.Billing, PayrollConstants.Features.Payroll);

        // Decided through the report service, as on the report's page: no approval policy asks for it.
        await _host.DecideOnThePageAsync(tenant);

        var cancellationToken = TestContext.Current.CancellationToken;

        var categoryId = await _host.InTenantAsync(tenant, async services =>
        {
            var staff = services.GetRequiredService<IStaffMemberManager>();
            var member = await staff.NewAsync(cancellationToken: cancellationToken);
            member.DisplayName = "Expense Person";
            member.UserId = Employee;
            member.EmployeeNumber = "E-901";
            await staff.CreateAsync(member, cancellationToken);

            var categories = services.GetRequiredService<ICatalogManager<ExpenseCategory>>();
            var category = await categories.NewAsync(cancellationToken: cancellationToken);
            category.Name = "Site travel";
            category.MarkupPercent = 10m;
            await categories.CreateAsync(category, cancellationToken);

            return category.ItemId;
        });

        var reportId = await _host.InTenantAsync(tenant, async services =>
        {
            var service = services.GetRequiredService<IExpenseReportService>();
            var created = await service.CreateAsync(Employee, "Expense Person", "Customer visit", cancellationToken);
            Assert.True(created.Succeeded, string.Join(" ", created.Errors));

            var id = created.Report.ItemId;
            var items = new[]
            {
                // Billable, paid personally, on the project: billed, a project cost, reimbursed.
                new ExpenseItem { Id = "train", Date = new DateOnly(2026, 11, 9), CategoryId = categoryId, Description = "Train", Amount = 120m, Currency = "USD", Justification = "The receipt is with the customer.", Billable = true, AccountId = AccountId, ProjectId = ProjectId },

                // Billable, on the company card: billed, not reimbursed.
                new ExpenseItem { Id = "hotel", Date = new DateOnly(2026, 11, 9), CategoryId = categoryId, Description = "Hotel", Merchant = "Harbor Inn", Amount = 300m, Currency = "USD", Justification = "The receipt is with the customer.", Billable = true, AccountId = AccountId, PaymentMethod = ExpensePaymentMethod.CompanyCard },

                // Not billable, paid personally, on the project: a project cost, reimbursed.
                new ExpenseItem { Id = "parking", Date = new DateOnly(2026, 11, 10), CategoryId = categoryId, Description = "Parking", Amount = 15m, Currency = "USD", ProjectId = ProjectId },

                // Billable but rejected: nothing.
                new ExpenseItem { Id = "minibar", Date = new DateOnly(2026, 11, 10), CategoryId = categoryId, Description = "Minibar", Amount = 40m, Currency = "USD", Justification = "The receipt is with the customer.", Billable = true, AccountId = AccountId, ProjectId = ProjectId },
            };

            foreach (var item in items)
            {
                var saved = await service.SaveItemAsync(id, item, cancellationToken);
                Assert.True(saved.Succeeded, string.Join(" ", saved.Errors));
            }

            var submitted = await service.SubmitAsync(id, new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Employee)], "Test")), cancellationToken);
            Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));

            return id;
        });

        // Act: approve with the minibar rejected, then hear the approval again and bill again.
        var approved = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IExpenseReportService>().ApproveAsync(reportId, "Approver", ["minibar"], cancellationToken));
        var again = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IExpenseReportService>().ApproveAsync(reportId, "Approver", [], cancellationToken));

        await _host.InTenantAsync(tenant, async services =>
        {
            var report = await services.GetRequiredService<IExpenseReportService>().FindAsync(reportId, cancellationToken);

            foreach (var observer in services.GetServices<IExpenseObserver>())
            {
                await observer.OnApprovedAsync(report, cancellationToken);
            }
        });

        // Assert: the approval, once.
        Assert.True(approved.Succeeded, string.Join(" ", approved.Errors));
        Assert.False(again.Succeeded);

        var (report, billable, costs, inputs) = await _host.InTenantAsync(tenant, async services =>
        {
            var report = await services.GetRequiredService<IExpenseReportService>().FindAsync(reportId, cancellationToken);
            var billable = (await services.GetRequiredService<IBillableItemManager>().GetAllAsync(cancellationToken))
                .Where(item => item.SourceType == ExpensesConstants.BillableSourceType)
                .ToList();
            var costSource = services.GetServices<IProjectCostSource>().Single(source => source.GetType().Name == "ProjectExpenseCostSource");
            var costs = await costSource.GetCostsAsync(new Project { ItemId = ProjectId, Currency = "USD" }, [], cancellationToken);
            var payInputs = services.GetServices<IPayInputSource>().Single(source => source.SourceKind == "ExpenseReport");
            var inputs = await payInputs.GetInputsAsync(new PayInputQuery(), cancellationToken);

            return (report, billable, costs, inputs);
        });

        Assert.Equal(ExpenseReportStatus.Approved, report.Status);

        // Billing: the train and the hotel, once each, for the account, at the category's markup; each recorded on its expense.
        Assert.Equal(["hotel", "train"], billable.Select(item => item.SourceId.Split(':')[1]).Order(StringComparer.Ordinal));
        Assert.All(billable, item =>
        {
            Assert.Equal(new PartyRef(PartyKinds.Account, AccountId), item.Party);
            Assert.Equal(DocumentLineKind.Expense, item.Kind);
            Assert.Equal(10m, item.MarkupPercent);
            Assert.Equal("USD", item.Currency);
        });
        Assert.Equal(420m, billable.Sum(item => item.UnitCost * item.Quantity));
        Assert.Equal(billable.Select(item => item.ItemId).Order(StringComparer.Ordinal), report.Items.Where(item => item.BillableItemId is not null).Select(item => item.BillableItemId).Order(StringComparer.Ordinal));

        // Project: the train and the parking; the rejected minibar costs nothing.
        Assert.Equal([15m, 120m], costs.Select(cost => cost.Amount).Order());
        Assert.All(costs, cost => Assert.Equal(ProjectCostCategory.Expense, cost.Category));

        // Payroll: one reimbursement of what was paid personally and approved.
        var input = Assert.Single(inputs);
        Assert.Equal(reportId, input.SourceId);
        Assert.Equal(135m, input.Amount);
        Assert.False(input.Consumed);

        // A pay run takes it once: the report is reimbursed and no longer offered; voiding the run gives it back.
        var afterRun = await _host.InTenantAsync(tenant, async services =>
        {
            var source = services.GetServices<IPayInputSource>().Single(source => source.SourceKind == "ExpenseReport");
            await source.MarkConsumedAsync("run-1", [reportId], cancellationToken);
            await source.MarkConsumedAsync("run-2", [reportId], cancellationToken);

            return true;
        });
        var (taken, offered) = await _host.InTenantAsync(tenant, async services =>
        {
            var report = await services.GetRequiredService<IExpenseReportService>().FindAsync(reportId, cancellationToken);
            var offered = await services.GetServices<IPayInputSource>().Single(source => source.SourceKind == "ExpenseReport").GetInputsAsync(new PayInputQuery(), cancellationToken);

            return (report, offered);
        });

        Assert.True(afterRun);
        Assert.Equal(ExpenseReportStatus.Reimbursed, taken.Status);
        Assert.Equal("run-1", taken.PayInputConsumerId);
        Assert.Empty(offered);

        await _host.InTenantAsync(tenant, services => services.GetServices<IPayInputSource>().Single(source => source.SourceKind == "ExpenseReport").ReleaseAsync("run-1", [reportId], cancellationToken));

        var released = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IExpenseReportService>().FindAsync(reportId, cancellationToken));

        Assert.Equal(ExpenseReportStatus.Approved, released.Status);
        Assert.Null(released.PayInputConsumerId);
    }
}
