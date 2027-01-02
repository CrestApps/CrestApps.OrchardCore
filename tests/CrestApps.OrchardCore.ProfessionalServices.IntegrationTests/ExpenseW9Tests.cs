using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Expenses;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Testing;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// Expenses end to end on a tenant set up from the Professional Services recipe: a person submits an expense report with an
/// expense outside policy; Approvals asks the Expense reports policy's approver, then someone who approves policy
/// exceptions; the approved billable expenses go to billing review once each, are approved there and posted to the
/// customer's draft invoice; finance marks the report reimbursed.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class ExpenseW9Tests
{
    private const string AccountId = "acc-w9";

    private readonly ProfessionalServicesTestHost _host;

    public ExpenseW9Tests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task W9_SubmitApproveBillReimburse()
    {
        // Arrange: the person, an approver (Finance) and an executive who approves policy exceptions.
        var tenant = await _host.CreateTenantAsync(ExpensesConstants.Features.Billing);
        var cancellationToken = TestContext.Current.CancellationToken;
        var employee = await UserAsync(tenant, "w9-employee", "Field Technician");
        var finance = await UserAsync(tenant, "w9-finance", "Finance");
        var executive = await UserAsync(tenant, "w9-executive", "Executive");

        // Act 1: the person files two billable expenses, one over the recipe's limit of 2,500, and submits.
        var reportId = await _host.InTenantAsync(tenant, async services =>
        {
            var travel = (await services.GetRequiredService<ICatalogManager<ExpenseCategory>>().GetAllAsync(cancellationToken)).Single(category => category.Name == "Travel");
            var reports = services.GetRequiredService<IExpenseReportService>();
            var created = await reports.CreateAsync(employee.UserId, employee.UserName, "Customer rollout", cancellationToken);
            Assert.True(created.Succeeded, string.Join(" ", created.Errors));

            foreach (var item in new[]
            {
                new ExpenseItem { Id = "taxi", Date = new DateOnly(2026, 11, 16), CategoryId = travel.ItemId, Description = "Taxi to site", Merchant = "City Cabs", Amount = 22m, Currency = "USD", Billable = true, AccountId = AccountId },
                new ExpenseItem { Id = "flight", Date = new DateOnly(2026, 11, 15), CategoryId = travel.ItemId, Description = "Flight", Merchant = "Air Lines", Amount = 2800m, Currency = "USD", Billable = true, AccountId = AccountId, Justification = "Booked late at the customer's request." },
            })
            {
                var saved = await reports.SaveItemAsync(created.Report.ItemId, item, cancellationToken);
                Assert.True(saved.Succeeded, string.Join(" ", saved.Errors));
            }

            var submitted = await reports.SubmitAsync(created.Report.ItemId, await PrincipalAsync(services, employee), cancellationToken);
            Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));

            return created.Report.ItemId;
        });

        var request = await PendingAsync(tenant, reportId);

        // Assert 1: the request has the policy's stage and the policy exception stage; the person can't decide it.
        Assert.NotNull(request);
        Assert.Equal(2, request.Stages.Count);
        Assert.Contains(employee.UserId, request.SubjectUserIds);
        Assert.False((await DecideAsync(tenant, request.ItemId, employee)).Succeeded);

        // Act 2: Finance approves the first stage; the report waits for the exception stage.
        var first = await DecideAsync(tenant, request.ItemId, finance);
        var waiting = await ReportAsync(tenant, reportId);

        Assert.True(first.Succeeded, string.Join(" ", first.Errors));
        Assert.Equal(ExpenseReportStatus.Submitted, waiting.Status);

        // Act 3: the executive approves the exception stage; the report is approved and its expenses billed once.
        var second = await DecideAsync(tenant, request.ItemId, executive);
        var approved = await ReportAsync(tenant, reportId);
        var items = await ExpenseItemsAsync(tenant);

        Assert.True(second.Succeeded, string.Join(" ", second.Errors));
        Assert.Equal(ApprovalStatus.Approved, second.Request.Status);
        Assert.Equal(ExpenseReportStatus.Approved, approved.Status);
        Assert.Equal(2, items.Count);
        Assert.All(approved.Items, item => Assert.Contains(items, billable => billable.ItemId == item.BillableItemId));

        // Act 4: billing review approves and posts them to the customer's draft invoice.
        var posted = await _host.InTenantAsync(tenant, async services =>
        {
            var review = services.GetRequiredService<IBillingReviewService>();
            var reviewer = new BillingReviewer(finance.UserId, finance.UserName);
            var ok = await review.ApproveAsync([.. items.Select(item => item.ItemId)], reviewer, cancellationToken);
            Assert.True(ok.Succeeded, string.Join(" ", ok.Errors));

            return await review.PostAsync(new BillingPostRequest { CutOffDate = new DateOnly(2026, 11, 30) }, cancellationToken);
        });
        var lines = await _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<IInvoiceManager>().GetAllAsync(cancellationToken))
            .Where(invoice => invoice.SourceType == InvoicingConstants.BillingReview.InvoiceSourceType)
            .SelectMany(invoice => invoice.Lines)
            .ToList());

        Assert.True(posted.Succeeded, string.Join(" ", posted.Errors));
        Assert.Equal(items.Select(item => item.ItemId).Order(StringComparer.Ordinal), posted.PostedItemIds.Order(StringComparer.Ordinal));
        Assert.Equal(2, lines.Count);
        Assert.Equal(2822m, lines.Sum(line => line.Quantity * line.UnitPrice));

        // Act 5: finance marks it reimbursed.
        var reimbursed = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IExpenseReportService>().MarkReimbursedAsync([reportId], "Bank run 48", cancellationToken));

        Assert.Equal(ExpenseReportStatus.Reimbursed, Assert.Single(reimbursed).Status);
    }

    private Task<User> UserAsync(TestTenant tenant, string name, string role)
        => _host.InTenantAsync(tenant, async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();
            var created = await users.CreateAsync(new User { UserName = name, Email = $"{name}@example.com", EmailConfirmed = true, RoleNames = [role] }, TestSiteLogin.Password);

            Assert.True(created.Succeeded, string.Join(" ", created.Errors.Select(error => error.Description)));

            return (User)await users.FindByNameAsync(name);
        });

    private static async Task<ClaimsPrincipal> PrincipalAsync(IServiceProvider services, User user)
        => await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(await services.GetRequiredService<UserManager<IUser>>().FindByIdAsync(user.UserId));

    private Task<ApprovalRequest> PendingAsync(TestTenant tenant, string reportId)
        => _host.InTenantAsync(tenant, services => services.GetRequiredService<IApprovalRequestManager>().FindPendingAsync(ExpensesConstants.ApprovalTypes.ExpenseReport, reportId, cancellationToken: TestContext.Current.CancellationToken));

    private Task<ApprovalResult> DecideAsync(TestTenant tenant, string requestId, User user)
        => _host.InTenantAsync(tenant, async services =>
        {
            var request = await services.GetRequiredService<IApprovalRequestManager>().FindByIdAsync(requestId, TestContext.Current.CancellationToken);

            return await services.GetRequiredService<IApprovalService>().DecideAsync(request, await PrincipalAsync(services, user), ApprovalDecisionKind.Approve, "Fine.", TestContext.Current.CancellationToken);
        });

    private Task<ExpenseReport> ReportAsync(TestTenant tenant, string reportId)
        => _host.InTenantAsync(tenant, services => services.GetRequiredService<IExpenseReportService>().FindAsync(reportId, TestContext.Current.CancellationToken));

    private Task<List<BillableItem>> ExpenseItemsAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<IBillableItemManager>().GetAllAsync(TestContext.Current.CancellationToken))
            .Where(item => item.SourceType == ExpensesConstants.BillableSourceType)
            .ToList());
}
