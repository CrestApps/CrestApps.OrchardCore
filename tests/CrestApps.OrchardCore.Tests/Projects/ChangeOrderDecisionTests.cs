using System.Security.Claims;
using System.Text.Encodings.Web;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.ChangeOrders;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Projects.Workflows;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Tests.Projects;

/// <summary>
/// Who decides a change order: nobody on the project's page, in the portal or in a workflow while an approval request is
/// pending, and never the person who wrote it. A withdrawn request returns the submission it asked about to draft.
/// </summary>
public sealed class ChangeOrderDecisionTests
{
    private const string Author = "author";
    private const string Account = "acc-1";

    private readonly Mock<IApprovalRequestManager> _requests = new();
    private ApprovalRequest _pending;

    public ChangeOrderDecisionTests()
    {
        _requests.Setup(manager => manager.FindPendingAsync(ProjectsConstants.ApprovalTypes.ChangeOrder, It.IsAny<string>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, string id, string _, CancellationToken _) => _pending?.SubjectId == id ? _pending : null);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PendingRequest_NobodyDecidesOutsideIt(bool approve)
    {
        // Arrange
        await using var kit = await KitAsync();
        var (project, changeOrder) = await SubmittedAsync(kit);
        _pending = Request(changeOrder);

        // Act
        var held = await DecideAsync(kit, changeOrder.ItemId, approve);
        var stillSubmitted = await FindAsync(kit, changeOrder.ItemId);
        var budget = (await FindProjectAsync(kit, project.ItemId)).BudgetLines ?? [];

        // The approvers' decision closes the request first, then moves the change order.
        _pending = null;
        var decided = await DecideAsync(kit, changeOrder.ItemId, approve);

        // Assert
        Assert.False(held.Succeeded);
        Assert.Contains("waiting in Approvals", Assert.Single(held.Errors), StringComparison.Ordinal);
        Assert.Equal((ChangeOrderStatus.Submitted, null, null), (stillSubmitted.Status, stillSubmitted.DecidedUtc, stillSubmitted.DecidedBy));
        Assert.Empty(budget);
        Assert.True(decided.Succeeded, string.Join(" ", decided.Errors));
        Assert.Equal(approve ? ChangeOrderStatus.Applied : ChangeOrderStatus.Rejected, decided.Value.Status);
        Assert.Equal(["change:Submitted", approve ? "change:Applied" : "change:Rejected"], kit.Observer.Events.Where(text => text.StartsWith("change:", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("Approved")]
    [InlineData("Rejected")]
    public async Task PendingRequest_AWorkflowIsRefused(string status)
    {
        // Arrange
        await using var kit = await KitAsync();
        var (_, changeOrder) = await SubmittedAsync(kit);
        _pending = Request(changeOrder);
        var expressions = new Mock<IWorkflowExpressionEvaluator>();
        expressions.Setup(evaluator => evaluator.EvaluateAsync(It.IsAny<WorkflowExpression<string>>(), It.IsAny<WorkflowExecutionContext>(), It.IsAny<TextEncoder>()))
            .ReturnsAsync((WorkflowExpression<string> expression, WorkflowExecutionContext _, TextEncoder _) => expression.Expression);
        var context = new WorkflowExecutionContext(new WorkflowType { WorkflowTypeId = "t1" }, new Workflow { WorkflowId = "w1" }, new Dictionary<string, object>(), new Dictionary<string, object>(), new Dictionary<string, object>(), [], null, []);

        // Act
        var result = await kit.RunAsync(services => new DecideChangeOrderTask(services.GetRequiredService<ChangeOrderStore>(), services.GetRequiredService<IChangeOrderService>(), expressions.Object, RecipeRoundTrip.Localizer<DecideChangeOrderTask>())
        {
            ChangeOrder = changeOrder.ItemId,
            Status = status,
        }.ExecuteAsync(context, null));

        // Assert
        Assert.Equal(["Refused"], result.Outcomes);
        Assert.Equal(ChangeOrderStatus.Submitted, (await FindAsync(kit, changeOrder.ItemId)).Status);
    }

    [Fact]
    public async Task PendingRequest_ThePortalShowsItIsWaitingAndRefuses()
    {
        // Arrange
        await using var kit = await KitAsync();
        var (project, changeOrder) = await SubmittedAsync(kit);
        _pending = Request(changeOrder);

        // Act
        var waiting = await PortalAsync(kit, portal => portal.FindAsync("customer", project.ItemId, TestContext.Current.CancellationToken));
        var refused = await PortalAsync(kit, portal => portal.DecideAsync("customer", "Casey Customer", project.ItemId, changeOrder.ItemId, approve: true, null, TestContext.Current.CancellationToken));
        _pending = null;
        var open = await PortalAsync(kit, portal => portal.FindAsync("customer", project.ItemId, TestContext.Current.CancellationToken));
        var decided = await PortalAsync(kit, portal => portal.DecideAsync("customer", "Casey Customer", project.ItemId, changeOrder.ItemId, approve: true, null, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal((true, false), Assert.Single(waiting.ChangeOrders.Select(item => (item.WaitingForReview, item.CanDecide))));
        Assert.Contains("isn't ready for your decision yet", Assert.Single(refused.Errors), StringComparison.Ordinal);
        Assert.Equal((false, true), Assert.Single(open.ChangeOrders.Select(item => (item.WaitingForReview, item.CanDecide))));
        Assert.True(decided.Succeeded, string.Join(" ", decided.Errors));
    }

    [Fact]
    public async Task TheAuthor_IsRefusedWithoutARequest_AndSomeoneElseIsNot()
    {
        // Arrange
        await using var kit = await KitAsync();
        var (_, changeOrder) = await SubmittedAsync(kit);

        // Act
        var (author, other, nobody) = await kit.RunAsync(async services =>
        {
            var service = services.GetRequiredService<IChangeOrderService>();

            return (await service.GetDecisionBlockerAsync(changeOrder, Author, TestContext.Current.CancellationToken),
                await service.GetDecisionBlockerAsync(changeOrder, "someone-else", TestContext.Current.CancellationToken),
                await service.GetDecisionBlockerAsync(changeOrder, null, TestContext.Current.CancellationToken));
        });

        // Assert
        Assert.Contains("You wrote this change order", author, StringComparison.Ordinal);
        Assert.Null(other);
        Assert.Null(nobody);
    }

    [Theory]
    [InlineData(Author, true)]
    [InlineData("someone-else", false)]
    public async Task TheAuthor_IsRefusedByItsApprovalRequestToo(string userId, bool refused)
    {
        // Arrange
        await using var kit = await KitAsync();
        var (_, changeOrder) = await SubmittedAsync(kit);
        var context = new ApprovalDecidingContext { Request = Request(changeOrder), User = ProjectsKit.User(userId), Kind = ApprovalDecisionKind.Approve };

        // Act
        await kit.RunAsync(async services =>
        {
            await Handler(services).DecidingAsync(context, TestContext.Current.CancellationToken);

            return true;
        });

        // Assert
        Assert.Equal(refused, context.Errors.Count > 0);
    }

    [Fact]
    public async Task Submitting_AsksAboutThisSubmissionAndNotItsAuthor()
    {
        // Arrange
        var approvals = new Mock<IApprovalService>();
        ApprovalSubmission asked = null;
        approvals.Setup(service => service.RequestAsync(It.IsAny<ApprovalSubmission>(), It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>()))
            .Callback((ApprovalSubmission submission, ClaimsPrincipal _, CancellationToken _) => asked = submission)
            .ReturnsAsync(new ApprovalResult { Errors = ["No policy."] });
        var changeOrder = new ChangeOrder { ItemId = "co-1", Status = ChangeOrderStatus.Submitted, OwnerId = Author, SubmittedUtc = new DateTime(2026, 12, 1, 8, 30, 15, 900, DateTimeKind.Utc) };

        // Act
        await new ChangeOrderApprovalRequestObserver(approvals.Object, _requests.Object, new HttpContextAccessor(), NullLogger<ChangeOrderApprovalRequestObserver>.Instance)
            .OnChangeOrderChangedAsync(new Project { ItemId = "project-1" }, changeOrder, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([Author], asked.SubjectUserIds);
        Assert.Equal("20261201083015", asked.SubjectVersion);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CanceledRequest_ReturnsItsSubmissionToDraft(bool versioned)
    {
        // Arrange: a request made before submissions had a version has none.
        await using var kit = await KitAsync();
        var (_, changeOrder) = await SubmittedAsync(kit);
        var request = Request(changeOrder);
        request.SubjectVersion = versioned ? request.SubjectVersion : null;

        // Act
        await CancelAsync(kit, request);
        var returned = await FindAsync(kit, changeOrder.ItemId);
        var refused = await DecideAsync(kit, changeOrder.ItemId, approve: true);
        var submittedAgain = await kit.RunAsync(services => services.GetRequiredService<IChangeOrderService>().SubmitAsync(changeOrder.ItemId, null, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal((ChangeOrderStatus.Draft, null), (returned.Status, returned.SubmittedUtc));
        Assert.False(refused.Succeeded);
        Assert.True(submittedAgain.Succeeded, string.Join(" ", submittedAgain.Errors));
    }

    [Fact]
    public async Task CanceledRequest_OfAnEarlierSubmission_ChangesNothing()
    {
        // Arrange
        await using var kit = await KitAsync();
        var (_, changeOrder) = await SubmittedAsync(kit);
        var request = Request(changeOrder);
        request.SubjectVersion = "20200101000000";

        // Act
        await CancelAsync(kit, request);

        // Assert
        Assert.Equal(ChangeOrderStatus.Submitted, (await FindAsync(kit, changeOrder.ItemId)).Status);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CanceledRequest_OfADecidedChangeOrder_ChangesNothing(bool approve)
    {
        // Arrange
        await using var kit = await KitAsync();
        var (_, changeOrder) = await SubmittedAsync(kit);
        var request = Request(changeOrder);
        var decided = await DecideAsync(kit, changeOrder.ItemId, approve);

        // Act
        await CancelAsync(kit, request);

        // Assert
        Assert.Equal(decided.Value.Status, (await FindAsync(kit, changeOrder.ItemId)).Status);
    }

    private Task<ProjectsKit> KitAsync()
        => ProjectsKit.CreateAsync(services => services
            .AddChangeOrderDecisionCheck<ChangeOrderPendingApprovalCheck>()
            .AddSingleton(_requests.Object));

    private static async Task<(Project Project, ChangeOrder ChangeOrder)> SubmittedAsync(ProjectsKit kit)
    {
        var project = await kit.AddProjectAsync(project => project.AccountId = Account);
        var created = await kit.RunAsync(async services =>
        {
            var changeOrder = await services.GetRequiredService<ICatalogManager<ChangeOrder>>().NewAsync();

            changeOrder.ProjectId = project.ItemId;
            changeOrder.Title = "Extra room";
            changeOrder.Category = ProjectCostCategory.Labor;
            changeOrder.EffortDeltaMinutes = 60;
            changeOrder.AmountDelta = 200m;
            changeOrder.OwnerId = Author;

            return await services.GetRequiredService<IChangeOrderService>().CreateAsync(changeOrder, TestContext.Current.CancellationToken);
        });

        Assert.True(created.Succeeded, string.Join(" ", created.Errors));

        var submitted = await kit.RunAsync(services => services.GetRequiredService<IChangeOrderService>().SubmitAsync(created.Value.ItemId, null, TestContext.Current.CancellationToken));

        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));

        return (project, submitted.Value);
    }

    private static ApprovalRequest Request(ChangeOrder changeOrder)
        => new()
        {
            ItemId = "request-1",
            SubjectKind = ProjectsConstants.ApprovalTypes.ChangeOrder,
            SubjectId = changeOrder.ItemId,
            SubjectVersion = ChangeOrderApprovalTypeHandler.VersionOf(changeOrder),
            Status = ApprovalStatus.Pending,
        };

    private static ChangeOrderApprovalTypeHandler Handler(IServiceProvider services)
        => new(services.GetRequiredService<ChangeOrderStore>(), services.GetRequiredService<ICatalogManager<ChangeOrder>>(), services.GetRequiredService<ProjectStore>(), Mock.Of<IProjectAccessService>(), RecipeRoundTrip.Localizer<ChangeOrderApprovalTypeHandler>());

    private static Task<bool> CancelAsync(ProjectsKit kit, ApprovalRequest request)
        => kit.RunAsync(async services =>
        {
            await Handler(services).CanceledAsync(request, TestContext.Current.CancellationToken);

            return true;
        });

    private static Task<ProjectResult<ChangeOrder>> DecideAsync(ProjectsKit kit, string changeOrderId, bool approve)
        => kit.RunAsync(services => approve
            ? services.GetRequiredService<IChangeOrderService>().ApproveAsync(changeOrderId, "Priya", null, TestContext.Current.CancellationToken)
            : services.GetRequiredService<IChangeOrderService>().RejectAsync(changeOrderId, "Priya", null, TestContext.Current.CancellationToken));

    private static Task<ChangeOrder> FindAsync(ProjectsKit kit, string changeOrderId)
        => kit.RunAsync(services => services.GetRequiredService<ChangeOrderStore>().FindByIdAsync(changeOrderId, TestContext.Current.CancellationToken).AsTask());

    private static Task<Project> FindProjectAsync(ProjectsKit kit, string projectId)
        => kit.RunAsync(services => services.GetRequiredService<ProjectStore>().FindByIdAsync(projectId, TestContext.Current.CancellationToken).AsTask());

    private static Task<T> PortalAsync<T>(ProjectsKit kit, Func<ProjectPortalService, Task<T>> work)
    {
        var membership = new Mock<IPartyMembershipService>();
        membership.Setup(service => service.GetPartiesAsync("customer", It.IsAny<PartyAccess>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new PartyRef(PartyKinds.Account, Account)]);

        return kit.RunAsync(services => work(new ProjectPortalService(
            services.GetRequiredService<global::YesSql.ISession>(),
            services.GetRequiredService<IProjectService>(),
            services.GetRequiredService<IProjectTaskService>(),
            services.GetRequiredService<IChangeOrderService>(),
            membership.Object,
            RecipeRoundTrip.Localizer<ProjectPortalService>())));
    }
}
