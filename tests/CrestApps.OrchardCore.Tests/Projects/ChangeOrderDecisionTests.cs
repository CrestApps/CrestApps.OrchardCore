using System.Security.Claims;
using System.Text.Encodings.Web;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.ChangeOrders;
using CrestApps.OrchardCore.Projects.Core;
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
/// pending, and never the person who wrote it, last changed its figures or submitted it. A withdrawn request returns the
/// submission it asked about to draft, and a policy that leaves nobody to decide keeps it one.
/// </summary>
public sealed class ChangeOrderDecisionTests
{
    private const string Author = "author";
    private const string Editor = "editor";
    private const string Submitter = "submitter";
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

    [Theory]
    [InlineData(Author, true)]
    [InlineData(Author, false)]
    [InlineData(Editor, true)]
    [InlineData(Editor, false)]
    [InlineData(Submitter, true)]
    [InlineData(Submitter, false)]
    public async Task ApproveAndReject_RefuseThePersonWhoseFiguresTheseAre(string userId, bool approve)
    {
        // Arrange
        await using var kit = await KitAsync();
        var (project, changeOrder) = await SubmittedAsync(kit);

        // Act: straight to the service, as a caller that doesn't ask first would.
        var refused = await DecideAsync(kit, changeOrder.ItemId, approve, userId);
        var afterRefusal = await FindAsync(kit, changeOrder.ItemId);
        var budget = (await FindProjectAsync(kit, project.ItemId)).BudgetLines ?? [];
        var blocker = await kit.RunAsync(services => services.GetRequiredService<IChangeOrderService>().GetDecisionBlockerAsync(changeOrder, userId, TestContext.Current.CancellationToken));
        var decided = await DecideAsync(kit, changeOrder.ItemId, approve, "someone-else");

        // Assert
        Assert.False(refused.Succeeded);
        Assert.Equal([blocker], refused.Errors);
        Assert.Contains("You wrote, changed or submitted this change order", blocker, StringComparison.Ordinal);
        Assert.Equal((ChangeOrderStatus.Submitted, null), (afterRefusal.Status, afterRefusal.DecidedBy));
        Assert.Empty(budget);
        Assert.True(decided.Succeeded, string.Join(" ", decided.Errors));
    }

    [Theory]
    [InlineData("someone-else")]
    [InlineData(null)]
    public async Task ChangeOrder_IsOpenToSomeoneElseAndToAWorkflow(string userId)
    {
        // Arrange
        await using var kit = await KitAsync();
        var (_, changeOrder) = await SubmittedAsync(kit);

        // Act
        var blocker = await kit.RunAsync(services => services.GetRequiredService<IChangeOrderService>().GetDecisionBlockerAsync(changeOrder, userId, TestContext.Current.CancellationToken));

        // Assert
        Assert.Null(blocker);
    }

    [Fact]
    public void SetFigures_KeepsWhoChangedThemLast()
    {
        // Arrange
        var changeOrder = new ChangeOrder { OwnerId = Author, EffortDeltaMinutes = 60, AmountDelta = 200m };

        // Act
        changeOrder.SetFigures(60, 200m, "reader");
        var unchanged = changeOrder.FiguresChangedByUserId;
        changeOrder.SetFigures(90, 200m, "hours");
        var hours = changeOrder.FiguresChangedByUserId;
        changeOrder.SetFigures(90, 250m, "amount");

        // Assert
        Assert.Null(unchanged);
        Assert.Equal("hours", hours);
        Assert.Equal((90, 250m, "amount"), (changeOrder.EffortDeltaMinutes, changeOrder.AmountDelta, changeOrder.FiguresChangedByUserId));
    }

    [Theory]
    [InlineData(Author, true)]
    [InlineData(Editor, true)]
    [InlineData(Submitter, true)]
    [InlineData("someone-else", false)]
    public async Task ThePersonWhoseFiguresTheseAre_IsRefusedByTheApprovalRequestToo(string userId, bool refused)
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
    public async Task Submitting_AsksAboutThisSubmission_AndNobodyWhoseFiguresTheseAre()
    {
        // Arrange
        var approvals = new Mock<IApprovalService>();
        ApprovalSubmission asked = null;
        approvals.Setup(service => service.RequestAsync(It.IsAny<ApprovalSubmission>(), It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>()))
            .Callback((ApprovalSubmission submission, ClaimsPrincipal _, CancellationToken _) => asked = submission)
            .ReturnsAsync(new ApprovalResult { Errors = ["No policy."] });
        var changeOrder = new ChangeOrder { ItemId = "co-1", Status = ChangeOrderStatus.Submitted, OwnerId = Author, FiguresChangedByUserId = Editor, SubmittedByUserId = Submitter, SubmittedUtc = new DateTime(2026, 12, 1, 8, 30, 15, 900, DateTimeKind.Utc) };

        // Act
        await new ChangeOrderApprovalRequestObserver(approvals.Object, _requests.Object, new HttpContextAccessor(), NullLogger<ChangeOrderApprovalRequestObserver>.Instance)
            .OnChangeOrderChangedAsync(new Project { ItemId = "project-1" }, changeOrder, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([Author, Editor, Submitter], asked.SubjectUserIds);
        Assert.Equal("20261201083015", asked.SubjectVersion);
    }

    [Fact]
    public async Task RequestWithoutAVersion_IsAboutTheSubmissionThatWaits()
    {
        // Arrange: a workflow asks about the change order and names no version.
        await using var kit = await KitAsync();
        var (_, changeOrder) = await SubmittedAsync(kit);
        var submission = new ApprovalSubmission { SubjectKind = ProjectsConstants.ApprovalTypes.ChangeOrder, SubjectId = $" {changeOrder.ItemId} " };

        // Act
        var version = await kit.RunAsync(services => Handler(services).GetSubjectVersionAsync(submission, TestContext.Current.CancellationToken));

        // Assert: Approvals finds the pending request with this version, and doesn't replace it.
        Assert.NotNull(version);
        Assert.Equal(Request(changeOrder).SubjectVersion, version);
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
        Assert.Equal((ChangeOrderStatus.Draft, null, null), (returned.Status, returned.SubmittedUtc, returned.SubmittedByUserId));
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

    [Theory]
    [InlineData(new[] { Author, Editor }, false, "Nobody but its author")]
    [InlineData(new[] { Author, Editor }, true, "Nobody but its author")]
    [InlineData(new[] { Author, Submitter }, false, "someone else has to submit it")]
    [InlineData(new[] { Author, Submitter }, true, "someone else has to submit it")]
    [InlineData(new[] { Author, "finance" }, false, null)]
    [InlineData(new string[0], false, "Nobody but its author")]
    public async Task ChangeOrderNobodyMayDecide_StaysADraft(string[] approvers, bool subjectMayDecide, string reason)
    {
        // Arrange: a first stage anyone can approve, and a second one with these approvers.
        await using var kit = await KitAsync(services => services
            .AddSingleton(Simulator(subjectMayDecide, ["anyone"], approvers))
            .AddChangeOrderSubmitCheck<ChangeOrderApproversCheck>());
        var (_, changeOrder) = await DraftAsync(kit);

        // Act
        var result = await SubmitAsync(kit, changeOrder.ItemId);
        var after = await FindAsync(kit, changeOrder.ItemId);

        // Assert
        Assert.Equal(reason is null, result.Succeeded);
        Assert.Equal(reason is null ? ChangeOrderStatus.Submitted : ChangeOrderStatus.Draft, after.Status);

        if (reason is not null)
        {
            var error = Assert.Single(result.Errors);

            Assert.Contains(reason, error, StringComparison.Ordinal);
            Assert.Contains("'Change orders'", error, StringComparison.Ordinal);
            Assert.Null(after.SubmittedByUserId);
            Assert.DoesNotContain(kit.Observer.Events, text => text.StartsWith("change:", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task WithoutAPolicy_TheAuthorMaySubmit()
    {
        // Arrange
        var simulator = new Mock<IApprovalPolicySimulator>();
        simulator.Setup(service => service.SimulateAsync(It.IsAny<ApprovalSubmission>(), It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ApprovalSimulation { Errors = ["No policy."] });
        await using var kit = await KitAsync(services => services
            .AddSingleton(simulator.Object)
            .AddChangeOrderSubmitCheck<ChangeOrderApproversCheck>());
        var (_, changeOrder) = await DraftAsync(kit);

        // Act
        var result = await SubmitAsync(kit, changeOrder.ItemId, Author);

        // Assert
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
    }

    private Task<ProjectsKit> KitAsync(Action<IServiceCollection> configure = null)
        => ProjectsKit.CreateAsync(services =>
        {
            services
                .AddChangeOrderDecisionCheck<ChangeOrderPendingApprovalCheck>()
                .AddSingleton(_requests.Object);
            configure?.Invoke(services);
        });

    // Answers as the policy would: it leaves out who asks, and who the request is about unless they may decide.
    private static IApprovalPolicySimulator Simulator(bool subjectMayDecide, params string[][] stages)
    {
        var simulator = new Mock<IApprovalPolicySimulator>();
        simulator.Setup(service => service.SimulateAsync(It.IsAny<ApprovalSubmission>(), It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ApprovalSubmission submission, ClaimsPrincipal requester, CancellationToken _) => new ApprovalSimulation
            {
                Policy = new ApprovalPolicy { Name = "ChangeOrders", Title = "Change orders" },
                Stages = [.. stages.Select(approvers => new ApprovalSimulationStage
                {
                    RequiredApprovals = 1,
                    Approvers = [.. approvers
                        .Where(id => id != requester.FindFirstValue(ClaimTypes.NameIdentifier) && (subjectMayDecide || !submission.SubjectUserIds.Contains(id)))
                        .Select(id => new ApprovalSimulationApprover { UserId = id })],
                })],
            });

        return simulator.Object;
    }

    private static async Task<(Project Project, ChangeOrder ChangeOrder)> SubmittedAsync(ProjectsKit kit)
    {
        var (project, draft) = await DraftAsync(kit);
        var submitted = await SubmitAsync(kit, draft.ItemId);

        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));

        return (project, submitted.Value);
    }

    private static Task<ProjectResult<ChangeOrder>> SubmitAsync(ProjectsKit kit, string changeOrderId, string userId = Submitter)
        => kit.RunAsync(services => services.GetRequiredService<IChangeOrderService>().SubmitAsync(changeOrderId, ProjectsKit.User(userId), TestContext.Current.CancellationToken));

    private static async Task<(Project Project, ChangeOrder ChangeOrder)> DraftAsync(ProjectsKit kit)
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
            changeOrder.FiguresChangedByUserId = Editor;

            return await services.GetRequiredService<IChangeOrderService>().CreateAsync(changeOrder, TestContext.Current.CancellationToken);
        });

        Assert.True(created.Succeeded, string.Join(" ", created.Errors));

        return (project, created.Value);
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

    private static Task<ProjectResult<ChangeOrder>> DecideAsync(ProjectsKit kit, string changeOrderId, bool approve, string userId = null)
        => kit.RunAsync(services => approve
            ? services.GetRequiredService<IChangeOrderService>().ApproveAsync(changeOrderId, userId, "Priya", null, TestContext.Current.CancellationToken)
            : services.GetRequiredService<IChangeOrderService>().RejectAsync(changeOrderId, userId, "Priya", null, TestContext.Current.CancellationToken));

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
