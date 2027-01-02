using System.Net;
using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.Api;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Webhooks;
using CrestApps.OrchardCore.Webhooks.Core.Models;
using CrestApps.OrchardCore.Webhooks.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;
using OrchardCore.Modules;
using OrchardCore.Security;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// The projects API, <c>api/projects/v1</c>, on a real tenant set up from the Professional Services recipe: each endpoint runs in the
/// tenant's scope with the real project services, stores and permissions, as a signed-in user the tenant knows (a
/// bearer token needs an OpenID server, so the handlers are called with the principal the site makes for the user; the
/// route itself is called over HTTP to show it is mapped under the API scheme). A team member sees only their projects,
/// bad values are refused with problem details, the life cycles hold, and every <c>project.*</c> webhook event is queued
/// once with a payload that carries no money.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class ProjectsApiTests
{
    private const string MemberRole = "Project member";

    private static readonly string[] _features =
    [
        ProjectsConstants.Features.Api,
        WebhooksConstants.Feature.Webhooks,
    ];

    private readonly ProfessionalServicesTestHost _host;

    public ProjectsApiTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task TheRoute_IsMappedUnderTheApiScheme_AndRefusesACallerWithoutAToken()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(_features);
        var prefix = _host.GetSettings(tenant.Name).RequestUrlPrefix;
        using var http = new HttpClient { BaseAddress = _host.BaseAddress };

        // Act
        using var response = await http.GetAsync($"{prefix}/{ProjectsApiEndpoints.Prefix}/projects", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ATeamMember_SeesOnlyTheirProjects_WithoutMoney_AndMovesOnlyTheirOwnTasks()
    {
        // Arrange: project A managed by a project manager, project B with a team member on it.
        var tenant = await _host.CreateTenantAsync(_features);
        await CreateRoleAsync(tenant, MemberRole, ProjectsPermissions.ViewOwnProjects.Name);
        var manager = await UserAsync(tenant, "api-pm", "Project Manager");
        var member = await UserAsync(tenant, "api-member", MemberRole);
        await UserAsync(tenant, "api-tech", "Field Technician");

        var a = await CreateProjectAsync(tenant, new ProjectApiCreateRequest { Name = "Office move", StartDate = "2027-01-04", ManagerUserId = manager.UserId, Currency = "USD" });
        var b = await CreateProjectAsync(tenant, new ProjectApiCreateRequest { Name = "Server refresh", StartDate = "2027-01-04", Team = [new ProjectApiMember { UserId = member.UserId }] });
        var own = await CreateTaskAsync(tenant, b.Id, new ProjectTaskApiCreateRequest { Title = "Rack servers", AssigneeUserId = member.UserId });
        var other = await CreateTaskAsync(tenant, b.Id, new ProjectTaskApiCreateRequest { Title = "Order cables" });

        // Act
        var memberList = await CallAsync(tenant, "api-member", (context, services) => ProjectsApiEndpoints.ListAsync(null, null, null, null, null, null, context, Access(services), Projects(services)));
        var memberGetsA = await CallAsync(tenant, "api-member", (context, services) => ProjectsApiEndpoints.GetAsync(a.Number, context, Access(services), Store(services)));
        var memberGetsB = await CallAsync(tenant, "api-member", (context, services) => ProjectsApiEndpoints.GetAsync(b.Id, context, Access(services), Store(services)));
        var memberTasksOfA = await CallAsync(tenant, "api-member", (context, services) => ProjectsApiEndpoints.ListTasksAsync(a.Id, context, Access(services), Store(services), Tasks(services)));
        var memberRenamesB = await CallAsync(tenant, "api-member", (context, services) => ProjectsApiEndpoints.UpdateAsync(b.Id, new ProjectApiUpdateRequest { Name = "Renamed" }, context, Access(services), Store(services), Projects(services), services.GetRequiredService<IProjectScheduleService>(), services.GetRequiredService<ProjectReferenceCheck>()));
        var memberMovesOwn = await CallAsync(tenant, "api-member", (context, services) => ProjectsApiEndpoints.SetTaskStatusAsync(b.Id, own.Id, new ProjectTaskApiStatusRequest { Status = "InProgress" }, context, Access(services), Store(services), TaskStore(services), Tasks(services)));
        var memberMovesOther = await CallAsync(tenant, "api-member", (context, services) => ProjectsApiEndpoints.SetTaskStatusAsync(b.Id, other.Id, new ProjectTaskApiStatusRequest { Status = "InProgress" }, context, Access(services), Store(services), TaskStore(services), Tasks(services)));
        var memberTime = await CallAsync(tenant, "api-member", (context, services) => ProjectsApiEndpoints.TimeAsync(b.Id, context, Access(services), Store(services), Tasks(services), services));
        var managerList = await CallAsync(tenant, "api-pm", (context, services) => ProjectsApiEndpoints.ListAsync(null, null, null, null, null, null, context, Access(services), Projects(services)));
        var managerGetsB = await CallAsync(tenant, "api-pm", (context, services) => ProjectsApiEndpoints.GetAsync(b.Id, context, Access(services), Store(services)));
        var managerTime = await CallAsync(tenant, "api-pm", (context, services) => ProjectsApiEndpoints.TimeAsync(a.Id, context, Access(services), Store(services), Tasks(services), services));
        var technicianList = await CallAsync(tenant, "api-tech", (context, services) => ProjectsApiEndpoints.ListAsync(null, null, null, null, null, null, context, Access(services), Projects(services)));
        var memberCreates = await CallAsync(tenant, "api-member", (context, services) => ProjectsApiEndpoints.CreateAsync(new ProjectApiCreateRequest { Name = "Mine" }, context, services.GetRequiredService<IAuthorizationService>(), Access(services), services.GetRequiredService<ICatalogManager<Project>>(), Projects(services), services.GetRequiredService<ILocalClock>(), services));

        // Assert: the member sees B only, without its budget, and can't change it.
        var memberPage = Assert.IsType<Ok<ProjectApiPage<ProjectApiModel>>>(memberList.Result).Value;
        Assert.Equal(b.Id, Assert.Single(memberPage.Items).Id);
        Assert.Equal(1, memberPage.Total);
        Assert.Null(memberPage.Items[0].Budget);
        Assert.Equal(404, Assert.IsType<ProblemHttpResult>(memberGetsA.Result).StatusCode);
        Assert.Equal(404, Assert.IsType<ProblemHttpResult>(memberTasksOfA.Result).StatusCode);
        Assert.Null(Assert.IsType<Ok<ProjectApiModel>>(memberGetsB.Result).Value.Budget);
        Assert.Equal(403, Assert.IsType<ProblemHttpResult>(memberRenamesB.Result).StatusCode);
        Assert.Equal(403, Assert.IsType<ProblemHttpResult>(memberCreates.Result).StatusCode);

        // The assignee moves their own task, not someone else's.
        Assert.Equal("InProgress", Assert.IsType<Ok<ProjectTaskApiModel>>(memberMovesOwn.Result).Value.Status);
        Assert.Equal(403, Assert.IsType<ProblemHttpResult>(memberMovesOther.Result).StatusCode);

        // The time summary has no cost for the member, and a cost for the manager, who may see money.
        var summary = Assert.IsType<Ok<ProjectTimeApiSummary>>(memberTime.Result).Value;
        Assert.Equal(2, summary.Tasks.Count);
        Assert.Null(summary.ApprovedLaborCost);
        Assert.Equal(0m, Assert.IsType<Ok<ProjectTimeApiSummary>>(managerTime.Result).Value.ApprovedLaborCost);

        // The manager sees A only, with its budget.
        var managerPage = Assert.IsType<Ok<ProjectApiPage<ProjectApiModel>>>(managerList.Result).Value;
        Assert.Equal(a.Id, Assert.Single(managerPage.Items).Id);
        Assert.NotNull(managerPage.Items[0].Budget);
        Assert.Equal(404, Assert.IsType<ProblemHttpResult>(managerGetsB.Result).StatusCode);

        // Someone with no project permission lists nothing.
        Assert.Equal(403, Assert.IsType<ProblemHttpResult>(technicianList.Result).StatusCode);
    }

    [Fact]
    public async Task BadValues_AreRefused_WithProblemDetails_AndChangeNothing()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(_features);
        var project = await CreateProjectAsync(tenant, new ProjectApiCreateRequest { Name = "Network upgrade", StartDate = "2027-01-04" });
        var first = await CreateTaskAsync(tenant, project.Id, new ProjectTaskApiCreateRequest { Title = "Survey" });
        var second = await CreateTaskAsync(tenant, project.Id, new ProjectTaskApiCreateRequest { Title = "Install", Dependencies = [new ProjectTaskApiDependency { PredecessorTaskId = first.Id }] });

        // Act
        var noName = await AdminAsync(tenant, (context, services) => CreateAsync(context, services, new ProjectApiCreateRequest { Name = " " }));
        var badDate = await AdminAsync(tenant, (context, services) => CreateAsync(context, services, new ProjectApiCreateRequest { Name = "Late", StartDate = "2027-13-01" }));
        var badBilling = await AdminAsync(tenant, (context, services) => CreateAsync(context, services, new ProjectApiCreateRequest { Name = "Hourly", BillingMethod = "Hourly" }));
        var endBeforeStart = await AdminAsync(tenant, (context, services) => ProjectsApiEndpoints.UpdateAsync(project.Id, new ProjectApiUpdateRequest { Name = "Renamed", TargetEndDate = "2026-12-01" }, context, Access(services), Store(services), Projects(services), services.GetRequiredService<IProjectScheduleService>(), services.GetRequiredService<ProjectReferenceCheck>()));
        var badStatusFilter = await AdminAsync(tenant, (context, services) => ProjectsApiEndpoints.ListAsync(null, "Done", null, null, null, null, context, Access(services), Projects(services)));
        var unknownPredecessor = await AdminAsync(tenant, (context, services) => CreateTaskAsync(context, services, project.Id, new ProjectTaskApiCreateRequest { Title = "Test", Dependencies = [new ProjectTaskApiDependency { PredecessorTaskId = "nope" }] }));
        var badDependencyType = await AdminAsync(tenant, (context, services) => CreateTaskAsync(context, services, project.Id, new ProjectTaskApiCreateRequest { Title = "Test", Dependencies = [new ProjectTaskApiDependency { PredecessorTaskId = first.Id, Type = "Sideways" }] }));
        var cycle = await AdminAsync(tenant, (context, services) => ProjectsApiEndpoints.UpdateTaskAsync(project.Id, first.Id, new ProjectTaskApiUpdateRequest { Dependencies = [new ProjectTaskApiDependency { PredecessorTaskId = second.Id }] }, context, Access(services), Store(services), TaskStore(services), Tasks(services)));
        var badStatus = await AdminAsync(tenant, (context, services) => ProjectsApiEndpoints.SetTaskStatusAsync(project.Id, first.Id, new ProjectTaskApiStatusRequest { Status = "Done" }, context, Access(services), Store(services), TaskStore(services), Tasks(services)));
        var stored = await _host.InTenantAsync(tenant, services => Projects(services).FindAsync(project.Id, TestContext.Current.CancellationToken));
        var storedFirst = await _host.InTenantAsync(tenant, services => Tasks(services).FindAsync(first.Id, TestContext.Current.CancellationToken));

        // Assert
        Assert.Contains("Enter a name.", Errors(noName.Result));
        Assert.True(Problem(badDate.Result).Errors.ContainsKey(nameof(ProjectApiCreateRequest.StartDate)));
        Assert.True(Problem(badBilling.Result).Errors.ContainsKey(nameof(ProjectApiCreateRequest.BillingMethod)));
        Assert.Contains("The target end can't be before the start.", Errors(endBeforeStart.Result));
        Assert.True(Problem(badStatusFilter.Result).Errors.ContainsKey("status"));
        Assert.Contains("A dependency names a task the project doesn't have.", Errors(unknownPredecessor.Result));
        Assert.True(Problem(badDependencyType.Result).Errors.ContainsKey(nameof(ProjectTaskApiCreateRequest.Dependencies)));
        Assert.Contains("The dependencies would go round in a circle.", Errors(cycle.Result));
        Assert.True(Problem(badStatus.Result).Errors.ContainsKey(nameof(ProjectTaskApiStatusRequest.Status)));

        // A refused change saves nothing.
        Assert.Equal("Network upgrade", stored.Name);
        Assert.Null(stored.TargetEndDate);
        Assert.Empty(storedFirst.Dependencies);
        Assert.Equal(ProjectTaskStatus.NotStarted, storedFirst.Status);
    }

    [Fact]
    public async Task ARefusedStatusMove_SavesNothingOfTheChange()
    {
        // Arrange: a project in planning, and a completed one with an open task.
        var tenant = await _host.CreateTenantAsync(_features);
        var planning = await CreateProjectAsync(tenant, new ProjectApiCreateRequest { Name = "Phone system", StartDate = "2027-01-04" });
        var task = await CreateTaskAsync(tenant, planning.Id, new ProjectTaskApiCreateRequest { Title = "Port numbers" });
        var completed = await CreateProjectAsync(tenant, new ProjectApiCreateRequest { Name = "Wireless survey", StartDate = "2027-01-04" });
        await CreateTaskAsync(tenant, completed.Id, new ProjectTaskApiCreateRequest { Title = "Walk the site" });
        Assert.IsType<Ok<ProjectApiModel>>((await PatchAsync(tenant, completed.Id, new ProjectApiUpdateRequest { Status = "Active" })).Result);
        Assert.IsType<Ok<ProjectApiModel>>((await PatchAsync(tenant, completed.Id, new ProjectApiUpdateRequest { Status = "Completed" })).Result);

        // Act
        var skipped = await PatchAsync(tenant, planning.Id, new ProjectApiUpdateRequest { Name = "Renamed", StartDate = "2027-02-01", Status = "Completed" });
        var closed = await PatchAsync(tenant, completed.Id, new ProjectApiUpdateRequest { Name = "Renamed", Health = "Red", Status = "Closed" });
        var storedPlanning = await _host.InTenantAsync(tenant, services => Projects(services).FindAsync(planning.Id, TestContext.Current.CancellationToken));
        var storedTask = await _host.InTenantAsync(tenant, services => Tasks(services).FindAsync(task.Id, TestContext.Current.CancellationToken));
        var storedCompleted = await _host.InTenantAsync(tenant, services => Projects(services).FindAsync(completed.Id, TestContext.Current.CancellationToken));

        // Assert: both are refused for their status.
        Assert.Contains("A project can't go from Planning to Completed.", Problem(skipped.Result).Errors[nameof(ProjectApiUpdateRequest.Status)]);
        Assert.Contains(Problem(closed.Result).Errors[nameof(ProjectApiUpdateRequest.Status)], error => error.Contains("neither completed nor cancelled", StringComparison.Ordinal));

        // Nothing of either change is saved, the task's dates included.
        Assert.Equal(("Phone system", new DateOnly(2027, 1, 4), ProjectStatus.Planning), (storedPlanning.Name, storedPlanning.StartDate, storedPlanning.Status));
        Assert.Equal(new DateOnly(2027, 1, 4), DateOnly.FromDateTime(storedTask.StartUtc.Value));
        Assert.Equal(("Wireless survey", ProjectHealth.Green, ProjectStatus.Completed), (storedCompleted.Name, storedCompleted.Health, storedCompleted.Status));
    }

    [Fact]
    public async Task TheLifeCycles_Hold_AndAClosedProjectTakesNoTasks()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(_features);
        var project = await CreateProjectAsync(tenant, new ProjectApiCreateRequest { Name = "Website relaunch", StartDate = "2027-01-04" });
        var task = await CreateTaskAsync(tenant, project.Id, new ProjectTaskApiCreateRequest { Title = "Design" });

        // Act
        var skipToCompleted = await PatchAsync(tenant, project.Id, new ProjectApiUpdateRequest { Status = "Completed" });
        var closeInPlanning = await PatchAsync(tenant, project.Id, new ProjectApiUpdateRequest { Status = "Closed" });
        var active = await PatchAsync(tenant, project.Id, new ProjectApiUpdateRequest { Status = "Active", Health = "Amber", HealthComment = "Waiting on content." });
        var completed = await PatchAsync(tenant, project.Id, new ProjectApiUpdateRequest { Status = "Completed" });
        var closeWithOpenTask = await PatchAsync(tenant, project.Id, new ProjectApiUpdateRequest { Status = "Closed" });
        var closedWithReason = await PatchAsync(tenant, project.Id, new ProjectApiUpdateRequest { Status = "Closed", CloseOverrideReason = "The customer dropped the design task." });
        var taskOnClosed = await AdminAsync(tenant, (context, services) => CreateTaskAsync(context, services, project.Id, new ProjectTaskApiCreateRequest { Title = "Too late" }));
        var moveOnClosed = await AdminAsync(tenant, (context, services) => ProjectsApiEndpoints.SetTaskStatusAsync(project.Id, task.Id, new ProjectTaskApiStatusRequest { Status = "Completed" }, context, Access(services), Store(services), TaskStore(services), Tasks(services)));

        // Assert
        Assert.Contains("A project can't go from Planning to Completed.", Errors(skipToCompleted.Result));
        Assert.Contains("Only a completed project can be closed.", Errors(closeInPlanning.Result));

        var activeProject = Assert.IsType<Ok<ProjectApiModel>>(active.Result).Value;
        Assert.Equal("Active", activeProject.Status);
        Assert.Equal("Amber", activeProject.Health);
        Assert.Equal("Waiting on content.", activeProject.HealthComment);
        Assert.Equal("Completed", Assert.IsType<Ok<ProjectApiModel>>(completed.Result).Value.Status);
        Assert.Contains(Errors(closeWithOpenTask.Result), error => error.Contains("neither completed nor cancelled", StringComparison.Ordinal));

        var closed = Assert.IsType<Ok<ProjectApiModel>>(closedWithReason.Result).Value;
        Assert.Equal("Closed", closed.Status);
        Assert.Equal("The customer dropped the design task.", closed.CloseOverrideReason);
        Assert.Contains("Tasks can't be added to a closed or cancelled project.", Errors(taskOnClosed.Result));
        Assert.Contains("The tasks of a closed or cancelled project can't change.", Errors(moveOnClosed.Result));
    }

    [Fact]
    public async Task EveryProjectEvent_IsQueuedOnce_WithAPayloadWithoutMoney()
    {
        // Arrange: a webhook that takes every project event.
        var tenant = await _host.CreateTenantAsync(_features);
        var subscriptionId = await _host.InTenantAsync(tenant, async services =>
        {
            var subscription = new WebhookSubscription
            {
                ItemId = IdGenerator.GenerateId(),
                Name = "Project events",

                // Nothing listens here: the deliveries stay in the outbox, which is what the test reads.
                Url = "http://127.0.0.1:9/hooks",
                Events =
                [
                    ProjectWebhookEvents.Created,
                    ProjectWebhookEvents.StatusChanged,
                    ProjectWebhookEvents.TaskStatusChanged,
                    ProjectWebhookEvents.TaskRescheduled,
                    ProjectWebhookEvents.MilestoneAchieved,
                    ProjectWebhookEvents.BudgetThresholdReached,
                    ProjectWebhookEvents.ChangeOrderApproved,
                    ProjectWebhookEvents.Closed,
                ],
                ProtectedSecret = services.GetRequiredService<WebhookDispatcher>().NewProtectedSecret(),
                CreatedUtc = DateTime.UtcNow,
            };

            await services.GetRequiredService<IWebhookSubscriptionStore>().CreateAsync(subscription);

            return subscription.ItemId;
        });

        // Act: a project's whole life over the API, with a change order approved twice and a milestone completed twice.
        var project = await CreateProjectAsync(tenant, new ProjectApiCreateRequest { Name = "Data centre move", StartDate = "2027-01-04", Currency = "USD" });
        var work = await CreateTaskAsync(tenant, project.Id, new ProjectTaskApiCreateRequest { Title = "Move racks" });
        var milestone = await CreateTaskAsync(tenant, project.Id, new ProjectTaskApiCreateRequest { Title = "Racks live", Milestone = true, Dependencies = [new ProjectTaskApiDependency { PredecessorTaskId = work.Id }] });

        Assert.IsType<Ok<ProjectApiModel>>((await PatchAsync(tenant, project.Id, new ProjectApiUpdateRequest { StartDate = "2027-01-11" })).Result);
        Assert.IsType<Ok<ProjectApiModel>>((await PatchAsync(tenant, project.Id, new ProjectApiUpdateRequest { Status = "Active" })).Result);

        foreach (var (taskId, status) in new[] { (work.Id, "InProgress"), (work.Id, "Completed"), (milestone.Id, "Completed"), (milestone.Id, "InProgress"), (milestone.Id, "Completed") })
        {
            var moved = await AdminAsync(tenant, (context, services) => ProjectsApiEndpoints.SetTaskStatusAsync(project.Id, taskId, new ProjectTaskApiStatusRequest { Status = status }, context, Access(services), Store(services), TaskStore(services), Tasks(services)));

            Assert.IsType<Ok<ProjectTaskApiModel>>(moved.Result);
        }

        var changeOrderId = await ApprovedChangeOrderAsync(tenant, project.Id);

        Assert.IsType<Ok<ProjectApiModel>>((await PatchAsync(tenant, project.Id, new ProjectApiUpdateRequest { Status = "Completed" })).Result);
        Assert.IsType<Ok<ProjectApiModel>>((await PatchAsync(tenant, project.Id, new ProjectApiUpdateRequest { Status = "Closed" })).Result);

        var deliveries = await _host.InTenantAsync(tenant, async services =>
            (await services.GetRequiredService<IWebhookDeliveryStore>().PageAsync(subscriptionId, null, 0, 500, TestContext.Current.CancellationToken)).Deliveries);

        // Assert: each event as often as it happened, a repeat of a one-time event dropped.
        var byEvent = deliveries.GroupBy(delivery => delivery.EventName, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.ToList(), StringComparer.Ordinal);

        Assert.Single(byEvent[ProjectWebhookEvents.Created]);
        Assert.Equal(3, byEvent[ProjectWebhookEvents.StatusChanged].Count);
        Assert.Equal(5, byEvent[ProjectWebhookEvents.TaskStatusChanged].Count);
        Assert.Equal(2, byEvent[ProjectWebhookEvents.TaskRescheduled].Count);
        Assert.Single(byEvent[ProjectWebhookEvents.MilestoneAchieved]);
        Assert.Single(byEvent[ProjectWebhookEvents.ChangeOrderApproved]);
        Assert.Single(byEvent[ProjectWebhookEvents.Closed]);
        Assert.False(byEvent.ContainsKey(ProjectWebhookEvents.BudgetThresholdReached));

        // The payloads: the project, the record the event is about, never money.
        var created = Data(byEvent[ProjectWebhookEvents.Created][0]);
        Assert.Equal(project.Id, created["project"]["id"].GetValue<string>());
        Assert.Equal("Planning", created["project"]["status"].GetValue<string>());

        var statuses = byEvent[ProjectWebhookEvents.StatusChanged].Select(Data).Select(data => (data["previousStatus"].GetValue<string>(), data["project"]["status"].GetValue<string>())).ToList();
        Assert.Contains(("Planning", "Active"), statuses);
        Assert.Contains(("Active", "Completed"), statuses);
        Assert.Contains(("Completed", "Closed"), statuses);

        var achieved = Data(byEvent[ProjectWebhookEvents.MilestoneAchieved][0]);
        Assert.Equal(milestone.Id, achieved["milestone"]["id"].GetValue<string>());
        Assert.True(achieved["milestone"]["isMilestone"].GetValue<bool>());

        Assert.All(byEvent[ProjectWebhookEvents.TaskRescheduled].Select(Data), data => Assert.Equal("2027-01-11", data["project"]["startDate"].GetValue<string>()));

        var approved = Data(byEvent[ProjectWebhookEvents.ChangeOrderApproved][0]);
        Assert.Equal(changeOrderId, approved["changeOrder"]["id"].GetValue<string>());
        Assert.Equal(120, approved["changeOrder"]["effortDeltaMinutes"].GetValue<int>());
        Assert.Null(approved["changeOrder"]["amountDelta"]);

        Assert.Equal("Closed", Data(byEvent[ProjectWebhookEvents.Closed][0])["project"]["status"].GetValue<string>());

        Assert.All(deliveries, delivery =>
        {
            var data = Data(delivery);

            Assert.Null(data["project"]["budget"]);
            Assert.DoesNotContain("\"amount", delivery.Payload, StringComparison.OrdinalIgnoreCase);
        });
    }

    private async Task<string> ApprovedChangeOrderAsync(TestTenant tenant, string projectId)
    {
        var changeOrderId = await _host.InTenantAsync(tenant, async services =>
        {
            var changeOrder = await services.GetRequiredService<ICatalogManager<ChangeOrder>>().NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            changeOrder.ProjectId = projectId;
            changeOrder.Title = "Extra cabling";
            changeOrder.Category = ProjectCostCategory.Labor;
            changeOrder.EffortDeltaMinutes = 120;
            changeOrder.AmountDelta = 250m;

            var created = await services.GetRequiredService<IChangeOrderService>().CreateAsync(changeOrder, TestContext.Current.CancellationToken);

            Assert.True(created.Succeeded, string.Join(" ", created.Errors));

            var submitted = await services.GetRequiredService<IChangeOrderService>().SubmitAsync(created.Value.ItemId, null, TestContext.Current.CancellationToken);

            Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));

            return created.Value.ItemId;
        });

        // Approved twice: the second finds it applied and changes nothing.
        foreach (var attempt in new[] { 1, 2 })
        {
            await _host.InTenantAsync(tenant, async services =>
            {
                var approved = await services.GetRequiredService<IChangeOrderService>().ApproveAsync(changeOrderId, null, "sponsor", $"Attempt {attempt}", TestContext.Current.CancellationToken);

                Assert.True(approved.Succeeded, string.Join(" ", approved.Errors));
            });
        }

        return changeOrderId;
    }

    private async Task<ProjectApiModel> CreateProjectAsync(TestTenant tenant, ProjectApiCreateRequest request)
    {
        var result = await AdminAsync(tenant, (context, services) => CreateAsync(context, services, request));

        return Assert.IsType<Created<ProjectApiModel>>(result.Result).Value;
    }

    private async Task<ProjectTaskApiModel> CreateTaskAsync(TestTenant tenant, string projectId, ProjectTaskApiCreateRequest request)
    {
        var result = await AdminAsync(tenant, (context, services) => CreateTaskAsync(context, services, projectId, request));

        return Assert.IsType<Created<ProjectTaskApiModel>>(result.Result).Value;
    }

    private Task<Results<Ok<ProjectApiModel>, ProblemHttpResult, ValidationProblem>> PatchAsync(TestTenant tenant, string projectId, ProjectApiUpdateRequest request)
        => AdminAsync(tenant, (context, services) => ProjectsApiEndpoints.UpdateAsync(projectId, request, context, Access(services), Store(services), Projects(services), services.GetRequiredService<IProjectScheduleService>(), services.GetRequiredService<ProjectReferenceCheck>()));

    private static Task<Results<Created<ProjectApiModel>, ProblemHttpResult, ValidationProblem>> CreateAsync(HttpContext context, IServiceProvider services, ProjectApiCreateRequest request)
        => ProjectsApiEndpoints.CreateAsync(request, context, services.GetRequiredService<IAuthorizationService>(), Access(services), services.GetRequiredService<ICatalogManager<Project>>(), Projects(services), services.GetRequiredService<ILocalClock>(), services);

    private static Task<Results<Created<ProjectTaskApiModel>, ProblemHttpResult, ValidationProblem>> CreateTaskAsync(HttpContext context, IServiceProvider services, string projectId, ProjectTaskApiCreateRequest request)
        => ProjectsApiEndpoints.CreateTaskAsync(projectId, request, context, Access(services), Store(services), services.GetRequiredService<ICatalogManager<ProjectTask>>(), Tasks(services));

    private Task<T> AdminAsync<T>(TestTenant tenant, Func<HttpContext, IServiceProvider, Task<T>> call)
        => CallAsync(tenant, TestSiteLogin.UserName, call);

    // Runs an endpoint in the tenant's scope as a request of the user would: the principal the site signs the user in
    // with, the tenant's services and the scope's unit of work.
    private Task<T> CallAsync<T>(TestTenant tenant, string userName, Func<HttpContext, IServiceProvider, Task<T>> call)
        => _host.InTenantAsync(tenant, async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();
            var principal = await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(await users.FindByNameAsync(userName));
            var context = services.GetRequiredService<IHttpContextAccessor>().HttpContext;

            context.User = principal;

            return await call(context, services);
        });

    private Task CreateRoleAsync(TestTenant tenant, string name, params string[] permissions)
        => _host.InTenantAsync(tenant, async services =>
        {
            var created = await services.GetRequiredService<RoleManager<IRole>>().CreateAsync(new Role { RoleName = name, RoleClaims = [.. permissions.Select(permission => RoleClaim.Create(permission))] });

            Assert.True(created.Succeeded, string.Join(" ", created.Errors.Select(error => error.Description)));
        });

    private Task<User> UserAsync(TestTenant tenant, string name, string role)
        => _host.InTenantAsync(tenant, async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();
            var created = await users.CreateAsync(new User { UserName = name, Email = $"{name}@example.com", EmailConfirmed = true, RoleNames = [role] }, TestSiteLogin.Password);

            Assert.True(created.Succeeded, string.Join(" ", created.Errors.Select(error => error.Description)));

            return (User)await users.FindByNameAsync(name);
        });

    private static JsonNode Data(WebhookDelivery delivery)
        => JsonNode.Parse(delivery.Payload)["data"];

    private static HttpValidationProblemDetails Problem(IResult result)
        => Assert.IsType<ValidationProblem>(result).ProblemDetails;

    private static IEnumerable<string> Errors(IResult result)
        => Problem(result).Errors.SelectMany(entry => entry.Value);

    private static IProjectAccessService Access(IServiceProvider services)
        => services.GetRequiredService<IProjectAccessService>();

    private static IProjectService Projects(IServiceProvider services)
        => services.GetRequiredService<IProjectService>();

    private static IProjectTaskService Tasks(IServiceProvider services)
        => services.GetRequiredService<IProjectTaskService>();

    private static ProjectStore Store(IServiceProvider services)
        => services.GetRequiredService<ProjectStore>();

    private static ProjectTaskStore TaskStore(IServiceProvider services)
        => services.GetRequiredService<ProjectTaskStore>();
}
