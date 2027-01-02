using System.Security.Claims;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Agreements.AuditTrail;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.AI.Suggestions.AuditTrail;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.Approvals.AuditTrail;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Expenses.AuditTrail;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Inventory.AuditTrail;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Projects.AuditTrail;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Rates.AuditTrail;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.ResourcePlanning.AuditTrail;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using Microsoft.AspNetCore.Http;
using Moq;
using OrchardCore.AuditTrail.Services;
using OrchardCore.AuditTrail.Services.Models;

namespace CrestApps.OrchardCore.Tests.AuditTrail;

/// <summary>
/// The professional services records write who changed what to the Audit Trail (security gaps G6 and G10): agreements, projects, expense
/// reports, purchase requisitions and orders, allocations, AI suggestion decisions, approval policies and rates.
/// </summary>
public sealed class ProfessionalServicesAuditTrailEventsTests
{
    private readonly List<AuditTrailContext> _recorded = [];
    private readonly IAuditTrailManager _manager;
    private readonly IHttpContextAccessor _signedIn;

    public ProfessionalServicesAuditTrailEventsTests()
    {
        var manager = new Mock<IAuditTrailManager>();
        manager.Setup(m => m.RecordEventAsync(It.IsAny<AuditTrailContext<AgreementAuditData>>())).Callback<AuditTrailContext<AgreementAuditData>>(_recorded.Add).Returns(Task.CompletedTask);
        manager.Setup(m => m.RecordEventAsync(It.IsAny<AuditTrailContext<ProjectAuditData>>())).Callback<AuditTrailContext<ProjectAuditData>>(_recorded.Add).Returns(Task.CompletedTask);
        manager.Setup(m => m.RecordEventAsync(It.IsAny<AuditTrailContext<ExpenseReportAuditData>>())).Callback<AuditTrailContext<ExpenseReportAuditData>>(_recorded.Add).Returns(Task.CompletedTask);
        manager.Setup(m => m.RecordEventAsync(It.IsAny<AuditTrailContext<AllocationAuditData>>())).Callback<AuditTrailContext<AllocationAuditData>>(_recorded.Add).Returns(Task.CompletedTask);
        manager.Setup(m => m.RecordEventAsync(It.IsAny<AuditTrailContext<InventoryDocumentAuditData>>())).Callback<AuditTrailContext<InventoryDocumentAuditData>>(_recorded.Add).Returns(Task.CompletedTask);
        manager.Setup(m => m.RecordEventAsync(It.IsAny<AuditTrailContext<AISuggestionAuditData>>())).Callback<AuditTrailContext<AISuggestionAuditData>>(_recorded.Add).Returns(Task.CompletedTask);
        manager.Setup(m => m.RecordEventAsync(It.IsAny<AuditTrailContext<ApprovalPolicyAuditData>>())).Callback<AuditTrailContext<ApprovalPolicyAuditData>>(_recorded.Add).Returns(Task.CompletedTask);
        manager.Setup(m => m.RecordEventAsync(It.IsAny<AuditTrailContext<WorkRoleAuditData>>())).Callback<AuditTrailContext<WorkRoleAuditData>>(_recorded.Add).Returns(Task.CompletedTask);
        manager.Setup(m => m.RecordEventAsync(It.IsAny<AuditTrailContext<RateCardAuditData>>())).Callback<AuditTrailContext<RateCardAuditData>>(_recorded.Add).Returns(Task.CompletedTask);
        _manager = manager.Object;

        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "user-1"), new Claim(ClaimTypes.Name, "pat")], "test"));
        _signedIn = new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = user } };
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Agreements_RecordAddChangeRemoveAndStatus_AsTheSignedInUser()
    {
        var handler = new AgreementAuditTrailHandler(_manager, _signedIn, Mock.Of<IServiceProvider>());
        var agreement = new Agreement { ItemId = "ag-1", Number = "AG-1", Name = "Support", AccountId = "acc-1", Status = AgreementStatus.Active };

        await handler.CreatedAsync(new CreatedContext<Agreement>(agreement), Token);
        await handler.UpdatedAsync(new UpdatedContext<Agreement>(agreement), Token);
        await handler.OnStatusChangedAsync(agreement, AgreementStatus.Draft, AgreementStatus.Active, Token);
        await handler.DeletedAsync(new DeletedContext<Agreement>(agreement), Token);

        Assert.Equal([AgreementsAuditTrailEvents.Created, AgreementsAuditTrailEvents.Updated, AgreementsAuditTrailEvents.StatusChanged, AgreementsAuditTrailEvents.Deleted], Names());
        var status = Data<AgreementAuditData>(2);
        Assert.Equal(("Draft", "Active", "acc-1"), (status.From, status.To, status.AccountId));
        Assert.All(_recorded, context => Assert.Equal(("user-1", "pat", "ag-1", AgreementsAuditTrailEvents.CategoryName), (context.UserId, context.UserName, context.CorrelationId, context.Category)));
    }

    [Fact]
    public async Task Projects_RecordAddChangeRemoveAndStatus_WithTheBudget()
    {
        var handler = new ProjectAuditTrailHandler(_manager, _signedIn);
        var project = new Project { ItemId = "p-1", Number = "P-1", Name = "Rollout", Status = ProjectStatus.OnHold, BudgetLines = [new() { Amount = 1000m }, new() { Amount = 250m }] };

        await handler.CreatedAsync(new CreatedContext<Project>(project), Token);
        await handler.UpdatedAsync(new UpdatedContext<Project>(project), Token);
        await handler.OnStatusChangedAsync(project, ProjectStatus.Active, Token);
        await handler.DeletedAsync(new DeletedContext<Project>(project), Token);

        Assert.Equal([ProjectsAuditTrailEvents.Created, ProjectsAuditTrailEvents.Updated, ProjectsAuditTrailEvents.StatusChanged, ProjectsAuditTrailEvents.Deleted], Names());
        Assert.Equal(("Active", "OnHold", 1250m), (Data<ProjectAuditData>(2).From, Data<ProjectAuditData>(2).To, Data<ProjectAuditData>(2).Budget));
    }

    [Fact]
    public async Task ExpenseReports_RecordAddChangeRemoveAndEachDecision()
    {
        var handler = new ExpenseReportAuditTrailHandler(_manager, _signedIn);
        var report = new ExpenseReport { ItemId = "x-1", Number = "X-1", Title = "Trip", UserId = "user-2", Currency = "USD", Status = ExpenseReportStatus.Approved, DecidedBy = "user-1" };

        await handler.CreatedAsync(new CreatedContext<ExpenseReport>(report), Token);
        await handler.UpdatedAsync(new UpdatedContext<ExpenseReport>(report), Token);
        await handler.OnSubmittedAsync(report, Token);
        await handler.OnApprovedAsync(report, Token);
        await handler.OnRejectedAsync(report, Token);
        await handler.OnReimbursedAsync(report, Token);
        await handler.DeletedAsync(new DeletedContext<ExpenseReport>(report), Token);

        Assert.Equal(
            [ExpensesAuditTrailEvents.Created, ExpensesAuditTrailEvents.Updated, ExpensesAuditTrailEvents.Submitted, ExpensesAuditTrailEvents.Approved, ExpensesAuditTrailEvents.Rejected, ExpensesAuditTrailEvents.Reimbursed, ExpensesAuditTrailEvents.Deleted],
            Names());
        Assert.Equal(("user-2", "user-1"), (Data<ExpenseReportAuditData>(3).OwnerUserId, Data<ExpenseReportAuditData>(3).DecidedBy));
    }

    [Fact]
    public async Task Allocations_RecordBookingChangeReleaseAndRemoval_WithWhatChanged()
    {
        var handler = new AllocationAuditTrailHandler(_manager, _signedIn);
        var before = new Allocation { ItemId = "al-1", WorkItem = new RecordRef("Project", "p-1"), StaffMemberId = "s-1", StartDate = new(2026, 12, 1), EndDate = new(2026, 12, 5), MinutesPerDay = 240 };
        var after = new Allocation { ItemId = "al-1", WorkItem = before.WorkItem, StaffMemberId = "s-1", StartDate = new(2026, 12, 1), EndDate = new(2026, 12, 12), MinutesPerDay = 240 };

        await handler.AllocationBookedAsync(before, Token);
        await handler.AllocationChangedAsync(after, before, Token);
        await handler.AllocationReleasedAsync(after, Token);
        await handler.DeletedAsync(new DeletedContext<Allocation>(after), Token);

        Assert.Equal([ResourcePlanningAuditTrailEvents.Booked, ResourcePlanningAuditTrailEvents.Changed, ResourcePlanningAuditTrailEvents.Released, ResourcePlanningAuditTrailEvents.Deleted], Names());
        Assert.Contains("2026-12-05", Data<AllocationAuditData>(1).Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PurchaseRequisitionsAndOrders_RecordAddChangeRemove_AndAStatusChangeAsItsOwnEvent()
    {
        var recorder = new InventoryAuditTrailRecorder(_manager, _signedIn);
        var requisitions = new PurchaseRequisitionAuditTrailHandler(recorder);
        var orders = new PurchaseOrderAuditTrailObserver(recorder);
        var requisition = new PurchaseRequisition { ItemId = "pr-1", Number = "PR-1", Title = "Laptops", Status = PurchaseRequisitionStatus.Submitted, Currency = "USD", Lines = [new() { Quantity = 2, UnitCost = 900m }] };
        var order = new PurchaseOrder { ItemId = "po-1", Number = "PO-1", Supplier = "Contoso", Status = PurchaseOrderStatus.Ordered, Currency = "USD", Lines = [new() { Ordered = 3, UnitCost = 10m }] };

        await requisitions.CreatedAsync(new CreatedContext<PurchaseRequisition>(requisition), Token);
        await requisitions.StatusChangedAsync(requisition, PurchaseRequisitionStatus.Draft, Token);
        await requisitions.DeletedAsync(new DeletedContext<PurchaseRequisition>(requisition), Token);
        await orders.CreatedAsync(order, Token);
        await orders.UpdatedAsync(order, PurchaseOrderStatus.Ordered, Token);
        await orders.UpdatedAsync(order, PurchaseOrderStatus.Draft, Token);
        await orders.DeletedAsync(order, Token);

        Assert.Equal(
            [
                InventoryAuditTrailEvents.RequisitionCreated, InventoryAuditTrailEvents.RequisitionStatusChanged, InventoryAuditTrailEvents.RequisitionDeleted,
                InventoryAuditTrailEvents.OrderCreated, InventoryAuditTrailEvents.OrderUpdated, InventoryAuditTrailEvents.OrderStatusChanged, InventoryAuditTrailEvents.OrderDeleted,
            ],
            Names());
        Assert.Equal(("Draft", "Submitted", 1800m), (Data<InventoryDocumentAuditData>(1).From, Data<InventoryDocumentAuditData>(1).To, Data<InventoryDocumentAuditData>(1).Total));
        Assert.Equal(("Draft", "Ordered", 30m), (Data<InventoryDocumentAuditData>(5).From, Data<InventoryDocumentAuditData>(5).To, Data<InventoryDocumentAuditData>(5).Total));
    }

    [Fact]
    public async Task AISuggestionDecisions_AreRecordedAsTheDecider_NeverWithTheSuggestionsText()
    {
        var observer = new AISuggestionAuditTrailObserver(_manager, _signedIn);
        var suggestion = new AISuggestion { ItemId = "s-1", Kind = "TicketReply", Subject = new RecordRef("Ticket", "t-1"), Status = AISuggestionStatus.Accepted, UserId = "user-2", DecidedByUserId = "user-1", Model = "gpt" };

        await observer.OnSuggestedAsync(suggestion, Token);
        await observer.OnDecidedAsync(suggestion, AISuggestionStatus.Pending, Token);

        var decided = Assert.Single(_recorded);
        Assert.Equal((AISuggestionsAuditTrailEvents.Decided, "user-1", "pat"), (decided.Name, decided.UserId, decided.UserName));
        Assert.Equal(("Pending", "Accepted", "user-2"), (Data<AISuggestionAuditData>(0).From, Data<AISuggestionAuditData>(0).To, Data<AISuggestionAuditData>(0).RequestedBy));
    }

    [Fact]
    public async Task ApprovalPolicies_RecordAddChangeAndRemove_WithTheirApprovers()
    {
        var handler = new ApprovalPolicyAuditTrailHandler(_manager, _signedIn);
        var policy = new ApprovalPolicy { ItemId = "ap-1", Name = "Expenses", Title = "Expenses", RequiredApprovals = 2 };

        await handler.CreatedAsync(new CreatedContext<ApprovalPolicy>(policy), Token);
        await handler.UpdatedAsync(new UpdatedContext<ApprovalPolicy>(policy), Token);
        await handler.DeletedAsync(new DeletedContext<ApprovalPolicy>(policy), Token);

        Assert.Equal([ApprovalsAuditTrailEvents.PolicyCreated, ApprovalsAuditTrailEvents.PolicyUpdated, ApprovalsAuditTrailEvents.PolicyDeleted], Names());
        Assert.Equal(2, Data<ApprovalPolicyAuditData>(1).RequiredApprovals);
        Assert.All(_recorded, context => Assert.Equal(("user-1", ApprovalsAuditTrailEvents.CategoryName), (context.UserId, context.Category)));
    }

    [Fact]
    public async Task WorkRolesAndRateCards_RecordAddChangeAndRemove_WithTheRates()
    {
        var roles = new WorkRoleAuditTrailHandler(_manager, _signedIn);
        var cards = new RateCardAuditTrailHandler(_manager, _signedIn);
        var role = new WorkRole { ItemId = "wr-1", Code = "DEV", Name = "Developer" };
        var card = new RateCard { ItemId = "rc-1", Name = "Standard", Currency = "USD", Status = RateCardStatus.Active, Lines = [new() { WorkRoleId = "wr-1", Value = 150m }] };

        await roles.CreatedAsync(new CreatedContext<WorkRole>(role), Token);
        await roles.UpdatedAsync(new UpdatedContext<WorkRole>(role), Token);
        await roles.DeletedAsync(new DeletedContext<WorkRole>(role), Token);
        await cards.CreatedAsync(new CreatedContext<RateCard>(card), Token);
        await cards.UpdatedAsync(new UpdatedContext<RateCard>(card), Token);
        await cards.DeletedAsync(new DeletedContext<RateCard>(card), Token);

        Assert.Equal(
            [RatesAuditTrailEvents.WorkRoleCreated, RatesAuditTrailEvents.WorkRoleUpdated, RatesAuditTrailEvents.WorkRoleDeleted, RatesAuditTrailEvents.RateCardCreated, RatesAuditTrailEvents.RateCardUpdated, RatesAuditTrailEvents.RateCardDeleted],
            Names());
        Assert.Equal("DEV", Data<WorkRoleAuditData>(0).Code);
        Assert.Equal((150m, "Active"), (Data<RateCardAuditData>(4).Lines.Single().Value, Data<RateCardAuditData>(4).Status));
    }

    private string[] Names()
        => _recorded.Select(context => context.Name).ToArray();

    private T Data<T>(int index)
        where T : class, new()
        => ((AuditTrailContext<T>)_recorded[index]).AuditTrailEventItem;
}
