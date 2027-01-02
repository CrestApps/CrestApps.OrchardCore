using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.Api;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Projects.Templates;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;
using OrchardCore.Security;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// Projects on a real tenant of the Professional Services recipe, through its pages, its API, the customer's portal and Approvals: a
/// project points only at an account and an agreement the person may view, of the same account; a change order waits for
/// its approval request wherever someone tries to decide it, and goes back to draft with a withdrawn one; and only the
/// people of a project log time on it, in a stage they may choose.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class ProjectReferencesAndDecisionsTests
{
    private const string OnboardingTemplate = "hhgv1zzn0c9637trmemydk2xe8";
    private const string OtherAccountError = "The agreement belongs to another account.";
    private const string HiddenAgreementError = "The agreement doesn't exist, or you may not view it.";

    private static readonly string[] _editor =
    [
        "AccessAdminPanel",
        "ViewContent",
        ProjectsPermissions.ManageProjects.Name,
        ProjectsPermissions.ViewAllProjects.Name,
    ];

    private readonly ProfessionalServicesTestHost _host;

    public ProjectReferencesAndDecisionsTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task AnotherAccountsAgreement_IsRefusedByTheEditorAndTheApi()
    {
        // Arrange: two accounts with an agreement each; one person sees every agreement, the other none.
        var tenant = await _host.CreateTenantAsync(ProjectsConstants.Features.Api, AgreementsConstants.Features.Agreements);
        await UserAsync(tenant, "sees-agreements", [.. _editor, AgreementsPermissions.ViewAgreements.Name]);
        await UserAsync(tenant, "sees-none", _editor);
        var contoso = await AccountAsync(tenant, "Contoso");
        var fabrikam = await AccountAsync(tenant, "Fabrikam");
        var own = await AgreementAsync(tenant, contoso, "Contoso support");
        var other = await AgreementAsync(tenant, fabrikam, "Fabrikam support");
        var project = await ProjectAsync(tenant, item => item.AccountId = contoso);

        // Act: the editor's form, with the agreement changed as a browser's tools could.
        var editorOther = await SaveProjectAsync(tenant, "sees-agreements", project.ItemId, contoso, other);
        var editorHidden = await SaveProjectAsync(tenant, "sees-none", project.ItemId, contoso, own);
        var afterEditor = await FindProjectAsync(tenant, project.ItemId);

        // The API, on a new project and on this one.
        var createdOther = await CallAsync(tenant, "sees-agreements", (context, services) => CreateAsync(context, services, new ProjectApiCreateRequest { Name = "New", AccountId = contoso, AgreementId = other }));
        var createdHidden = await CallAsync(tenant, "sees-none", (context, services) => CreateAsync(context, services, new ProjectApiCreateRequest { Name = "New", AccountId = contoso, AgreementId = own }));
        var patchedOther = await CallAsync(tenant, "sees-agreements", (context, services) => UpdateAsync(context, services, project.ItemId, new ProjectApiUpdateRequest { AgreementId = other }));
        var patchedHidden = await CallAsync(tenant, "sees-none", (context, services) => UpdateAsync(context, services, project.ItemId, new ProjectApiUpdateRequest { AgreementId = own }));
        var patchedAccount = await CallAsync(tenant, "sees-agreements", (context, services) => UpdateAsync(context, services, project.ItemId, new ProjectApiUpdateRequest { AccountId = "no-such-account" }));
        var afterApi = await FindProjectAsync(tenant, project.ItemId);
        var count = await _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<ICatalogManager<Project>>().GetAllAsync(TestContext.Current.CancellationToken)).Count());

        // The account's own agreement is saved, by both ways, and someone who can't see it may still save the project.
        var editorOwn = await SaveProjectAsync(tenant, "sees-agreements", project.ItemId, contoso, own);
        var editorUnchanged = await SaveProjectAsync(tenant, "sees-none", project.ItemId, contoso, own);
        var patchedOwn = await CallAsync(tenant, "sees-agreements", (context, services) => UpdateAsync(context, services, project.ItemId, new ProjectApiUpdateRequest { AgreementId = own }));
        var afterOwn = await FindProjectAsync(tenant, project.ItemId);

        // Assert
        Assert.Equal(HttpStatusCode.OK, editorOther.Status);
        Assert.Contains(OtherAccountError, editorOther.Html, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, editorHidden.Status);
        Assert.Contains(HiddenAgreementError, editorHidden.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("Contoso support", editorHidden.Html, StringComparison.Ordinal);
        Assert.Null(afterEditor.AgreementId);

        // The API gives a rule of the project itself, which its service checks, on the whole request.
        Assert.Contains(OtherAccountError, Error(createdOther.Result, string.Empty), StringComparison.Ordinal);
        Assert.Equal(HiddenAgreementError, Error(createdHidden.Result, nameof(Project.AgreementId)));
        Assert.Contains(OtherAccountError, Error(patchedOther.Result, string.Empty), StringComparison.Ordinal);
        Assert.Equal(HiddenAgreementError, Error(patchedHidden.Result, nameof(Project.AgreementId)));
        Assert.Contains("The account doesn't exist", Error(patchedAccount.Result, nameof(Project.AccountId)), StringComparison.Ordinal);
        Assert.Equal((contoso, null), (afterApi.AccountId, afterApi.AgreementId));
        Assert.Equal(1, count);

        Assert.Equal(HttpStatusCode.Redirect, editorOwn.Status);
        Assert.Equal(HttpStatusCode.Redirect, editorUnchanged.Status);
        Assert.IsType<Ok<ProjectApiModel>>(patchedOwn.Result);
        Assert.Equal(own, afterOwn.AgreementId);
    }

    [Fact]
    public async Task AProjectMadeByAWorkflow_StillSaves()
    {
        // Arrange: nobody is signed in, and the account is known only by its id.
        var tenant = await _host.CreateTenantAsync(ProjectsConstants.Features.Templates, AgreementsConstants.Features.Agreements);
        var context = new WorkflowExecutionContext(new WorkflowType { WorkflowTypeId = "t1" }, new Workflow { WorkflowId = "w1" }, new Dictionary<string, object>(), new Dictionary<string, object>(), new Dictionary<string, object>(), [], null, []);

        // Act
        var outcomes = await _host.InTenantAsync(tenant, async services =>
        {
            var task = ActivatorUtilities.CreateInstance<CreateProjectFromTemplateTask>(services, new PlainExpressions());
            task.Template = OnboardingTemplate;
            task.ProjectName = "From a workflow";
            task.Account = "acc-workflow";
            task.StartDate = "2027-01-04";

            return (await task.ExecuteAsync(context, null)).Outcomes.ToList();
        });
        var project = await FindProjectAsync(tenant, context.LastResult as string);

        // Assert
        Assert.Equal(["Done"], outcomes);
        Assert.Equal(("From a workflow", "acc-workflow", null), (project.Name, project.AccountId, project.AgreementId));
    }

    [Fact]
    public async Task AChangeOrderWaitingForReview_IsDecidedOnlyByItsApprovers_AndAWithdrawnOneGoesBackToDraft()
    {
        // Arrange: a policy for change orders, a customer who administers the account, and a submitted change order.
        var tenant = await _host.CreateTenantAsync(ProjectsConstants.Features.Portal);
        var staff = await UserAsync(tenant, "decides-changes", [.. _editor, ProjectsPermissions.ApproveChangeOrders.Name]);
        var approver = await UserAsync(tenant, "approves-changes", ProjectsPermissions.ViewAllProjects.Name);
        var customer = await UserAsync(tenant, "casey", "ViewContent");
        var account = await AccountAsync(tenant, "Contoso", customer);
        var project = await ProjectAsync(tenant, item => item.AccountId = account);
        await PolicyAsync(tenant, approver);
        var changeOrder = await SubmittedAsync(tenant, project.ItemId, staff.UserId);

        // Act: the page, the portal and the service (which a workflow calls) while the request is pending.
        using var staffSession = await _host.CreateClientAsync(tenant, staff.UserName);
        var token = Token((await GetAsync(staffSession, $"Admin/projects/detail/{project.ItemId}/edit")).Html);
        var tab = await GetAsync(staffSession, $"Admin/projects/detail/{project.ItemId}?tab=changes");
        var page = await PostAsync(staffSession, $"Admin/projects/change-orders/{changeOrder.ItemId}/approve", [token]);
        var afterPage = await FindChangeOrderAsync(tenant, changeOrder.ItemId);
        var portalPage = await _host.InTenantAsync(tenant, services => services.GetRequiredService<ProjectPortalService>().FindAsync(customer.UserId, project.ItemId, TestContext.Current.CancellationToken));
        var portal = await _host.InTenantAsync(tenant, services => services.GetRequiredService<ProjectPortalService>().DecideAsync(customer.UserId, customer.UserName, project.ItemId, changeOrder.ItemId, approve: true, null, TestContext.Current.CancellationToken));
        var service = await ApproveAsync(tenant, changeOrder.ItemId);
        var afterRefusals = await FindChangeOrderAsync(tenant, changeOrder.ItemId);

        // The request is withdrawn, so nothing is left to approve; submitted again, its approver decides it.
        var first = await PendingAsync(tenant, changeOrder.ItemId);
        var canceled = await _host.InTenantAsync(tenant, async services =>
        {
            var requests = services.GetRequiredService<IApprovalRequestManager>();

            return await services.GetRequiredService<IApprovalService>().CancelAsync(await requests.FindByIdAsync(first.ItemId, TestContext.Current.CancellationToken), "Withdrawn by the test.", TestContext.Current.CancellationToken);
        });
        var withdrawn = await FindChangeOrderAsync(tenant, changeOrder.ItemId);
        var approvedDraft = await ApproveAsync(tenant, changeOrder.ItemId);
        await SubmitAsync(tenant, changeOrder.ItemId);
        var second = await PendingAsync(tenant, changeOrder.ItemId);
        var decision = await _host.InTenantAsync(tenant, async services =>
        {
            var requests = services.GetRequiredService<IApprovalRequestManager>();

            return await services.GetRequiredService<IApprovalService>().DecideAsync(await requests.FindByIdAsync(second.ItemId, TestContext.Current.CancellationToken), await PrincipalAsync(services, approver.UserName), ApprovalDecisionKind.Approve, "Fine.", TestContext.Current.CancellationToken);
        });
        var applied = await FindChangeOrderAsync(tenant, changeOrder.ItemId);

        // Assert: refused everywhere, and told so.
        Assert.Equal([staff.UserId], first.SubjectUserIds);
        Assert.Equal(HttpStatusCode.OK, tab.Status);
        Assert.Contains("waiting in Approvals", tab.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("/approve", tab.Html, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.Redirect, page.Status);
        Assert.Contains("tab=changes", page.Location, StringComparison.Ordinal);
        Assert.Equal(ChangeOrderStatus.Submitted, afterPage.Status);
        Assert.True(portalPage.CanDecideChangeOrders);
        Assert.Equal((true, false), Assert.Single(portalPage.ChangeOrders.Select(item => (item.WaitingForReview, item.CanDecide))));
        Assert.Contains("isn't ready for your decision yet", Assert.Single(portal.Errors), StringComparison.Ordinal);
        Assert.Contains("waiting in Approvals", Assert.Single(service.Errors), StringComparison.Ordinal);
        Assert.Equal(ChangeOrderStatus.Submitted, afterRefusals.Status);

        Assert.True(canceled);
        Assert.Equal((ChangeOrderStatus.Draft, null), (withdrawn.Status, withdrawn.SubmittedUtc));
        Assert.False(approvedDraft.Succeeded);
        Assert.NotEqual(first.ItemId, second.ItemId);
        Assert.True(decision.Succeeded, string.Join(" ", decision.Errors));
        Assert.Equal((ChangeOrderStatus.Applied, approver.UserName), (applied.Status, applied.DecidedBy));
    }

    [Fact]
    public async Task TheAuthor_CantDecideTheirOwnChangeOrder_AndSomeoneElseCan()
    {
        // Arrange: no policy, so the project's page decides.
        var tenant = await _host.CreateTenantAsync();
        var author = await UserAsync(tenant, "writes-changes", [.. _editor, ProjectsPermissions.ApproveChangeOrders.Name]);
        var other = await UserAsync(tenant, "reads-changes", [.. _editor, ProjectsPermissions.ApproveChangeOrders.Name]);
        var project = await ProjectAsync(tenant);
        var changeOrder = await SubmittedAsync(tenant, project.ItemId, author.UserId);
        var path = $"Admin/projects/change-orders/{changeOrder.ItemId}/approve";

        // Act
        using var authorSession = await _host.CreateClientAsync(tenant, author.UserName);
        using var otherSession = await _host.CreateClientAsync(tenant, other.UserName);
        var refused = await PostAsync(authorSession, path, [Token((await GetAsync(authorSession, $"Admin/projects/detail/{project.ItemId}/edit")).Html)]);
        var afterAuthor = await FindChangeOrderAsync(tenant, changeOrder.ItemId);
        var notice = await GetAsync(authorSession, $"Admin/projects/detail/{project.ItemId}?tab=changes");
        await PostAsync(otherSession, path, [Token((await GetAsync(otherSession, $"Admin/projects/detail/{project.ItemId}/edit")).Html)]);
        var afterOther = await FindChangeOrderAsync(tenant, changeOrder.ItemId);

        // Assert
        Assert.Equal(HttpStatusCode.Redirect, refused.Status);
        Assert.Equal(ChangeOrderStatus.Submitted, afterAuthor.Status);
        Assert.Contains("You wrote, changed or submitted this change order", WebUtility.HtmlDecode(notice.Html), StringComparison.Ordinal);
        Assert.Equal((ChangeOrderStatus.Applied, other.UserName), (afterOther.Status, afterOther.DecidedBy));
    }

    [Fact]
    public async Task WhoeverChangedOrSubmittedAChangeOrder_CantApproveItOnThePage()
    {
        // Arrange: no policy, and a draft someone else wrote.
        var tenant = await _host.CreateTenantAsync();
        string[] permissions = [.. _editor, ProjectsPermissions.ApproveChangeOrders.Name, ProjectsPermissions.ViewProjectFinancials.Name];
        var editor = await UserAsync(tenant, "changes-figures", permissions);
        var submitter = await UserAsync(tenant, "submits-changes", permissions);
        var other = await UserAsync(tenant, "decides-later", permissions);
        var project = await ProjectAsync(tenant);
        var changeOrder = await DraftAsync(tenant, project.ItemId, "someone-who-left");
        var path = $"Admin/projects/change-orders/{changeOrder.ItemId}";

        // Act: one changes the amount on the edit page, one submits it, and each tries to approve it.
        using var editorSession = await _host.CreateClientAsync(tenant, editor.UserName);
        using var submitterSession = await _host.CreateClientAsync(tenant, submitter.UserName);
        using var otherSession = await _host.CreateClientAsync(tenant, other.UserName);
        var form = TestForm.Read((await GetAsync(editorSession, path + "/edit")).Html, actionContains: null).Fields;
        var amount = form.Single(field => field.Key.EndsWith("AmountDelta", StringComparison.Ordinal)).Key;
        var saved = await PostAsync(editorSession, path + "/edit", With(form, (amount, "9000")));
        var changed = await FindChangeOrderAsync(tenant, changeOrder.ItemId);
        await PostAsync(submitterSession, path + "/submit", [Token((await GetAsync(submitterSession, path + "/edit")).Html)]);
        var submitted = await FindChangeOrderAsync(tenant, changeOrder.ItemId);
        await PostAsync(editorSession, path + "/approve", [Token((await GetAsync(editorSession, $"Admin/projects/detail/{project.ItemId}/edit")).Html)]);
        var afterEditor = await FindChangeOrderAsync(tenant, changeOrder.ItemId);
        await PostAsync(submitterSession, path + "/approve", [Token((await GetAsync(submitterSession, $"Admin/projects/detail/{project.ItemId}/edit")).Html)]);
        var afterSubmitter = await FindChangeOrderAsync(tenant, changeOrder.ItemId);
        await PostAsync(otherSession, path + "/approve", [Token((await GetAsync(otherSession, $"Admin/projects/detail/{project.ItemId}/edit")).Html)]);
        var afterOther = await FindChangeOrderAsync(tenant, changeOrder.ItemId);

        // Assert
        Assert.Equal(HttpStatusCode.Redirect, saved.Status);
        Assert.Equal((9000m, editor.UserId, "someone-who-left"), (changed.AmountDelta, changed.FiguresChangedByUserId, changed.OwnerId));
        Assert.Equal((ChangeOrderStatus.Submitted, submitter.UserId), (submitted.Status, submitted.SubmittedByUserId));
        Assert.Equal(ChangeOrderStatus.Submitted, afterEditor.Status);
        Assert.Equal(ChangeOrderStatus.Submitted, afterSubmitter.Status);
        Assert.Equal((ChangeOrderStatus.Applied, other.UserName), (afterOther.Status, afterOther.DecidedBy));
    }

    [Fact]
    public async Task AChangeOrderOnlyItsAuthorCouldApprove_StaysADraft()
    {
        // Arrange: a real policy whose only approver wrote the change order.
        var tenant = await _host.CreateTenantAsync();
        var author = await UserAsync(tenant, "approves-alone", [.. _editor, ProjectsPermissions.ApproveChangeOrders.Name]);
        var second = await UserAsync(tenant, "approves-too", ProjectsPermissions.ViewAllProjects.Name);
        var project = await ProjectAsync(tenant);
        await PolicyAsync(tenant, author);
        var changeOrder = await DraftAsync(tenant, project.ItemId, author.UserId);
        var path = $"Admin/projects/change-orders/{changeOrder.ItemId}/submit";

        // Act: the author submits it, then the policy gets another approver.
        using var session = await _host.CreateClientAsync(tenant, author.UserName);
        var token = Token((await GetAsync(session, $"Admin/projects/detail/{project.ItemId}/edit")).Html);
        await PostAsync(session, path, [token]);
        var refused = await FindChangeOrderAsync(tenant, changeOrder.ItemId);
        var requests = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IApprovalRequestManager>().FindPendingAsync(ProjectsConstants.ApprovalTypes.ChangeOrder, changeOrder.ItemId, cancellationToken: TestContext.Current.CancellationToken));
        var notice = WebUtility.HtmlDecode((await GetAsync(session, $"Admin/projects/detail/{project.ItemId}?tab=changes")).Html);
        await _host.InTenantAsync(tenant, async services =>
        {
            var policies = services.GetRequiredService<INamedCatalogManager<ApprovalPolicy>>();
            var policy = (await policies.GetAllAsync(TestContext.Current.CancellationToken)).Single(entry => entry.Type == ProjectsConstants.ApprovalTypes.ChangeOrder);

            policy.Approvers.Add(new ApproverRule { Kind = ApproverRuleKinds.Users, Value = second.UserId });
            await policies.UpdateAsync(policy, null, TestContext.Current.CancellationToken);
        });
        await PostAsync(session, path, [token]);
        var submitted = await FindChangeOrderAsync(tenant, changeOrder.ItemId);

        // Assert
        Assert.Equal((ChangeOrderStatus.Draft, null), (refused.Status, refused.SubmittedByUserId));
        Assert.Null(requests);
        Assert.Contains("Nobody but its author, or whoever changed it, can approve this change order under the approval policy 'Change orders'.", notice, StringComparison.Ordinal);
        Assert.Equal((ChangeOrderStatus.Submitted, author.UserId), (submitted.Status, submitted.SubmittedByUserId));
    }

    [Fact]
    public async Task LoggingTime_IsForThePeopleOfTheProject_InAStageTheyMayChoose()
    {
        // Arrange: everyone here sees every project; one is on the project's team.
        var tenant = await _host.CreateTenantAsync();
        string[] permissions = ["AccessAdminPanel", ProjectsPermissions.ViewAllProjects.Name, TimeTrackerPermissions.TrackOwnTime.Name];
        var member = await UserAsync(tenant, "logs-time", permissions);
        var viewer = await UserAsync(tenant, "views-only", permissions);
        var project = await ProjectAsync(tenant, item => item.Team = [new ProjectMember { UserId = member.UserId }]);
        var taskId = await TaskAsync(tenant, project.ItemId);
        var managersOnly = await StageAsync(tenant, "Adjustment", selfService: false);
        var ownStage = await StageAsync(tenant, "Project work", selfService: true);
        var path = $"Admin/projects/tasks/{taskId}/time";

        // Act
        using var memberSession = await _host.CreateClientAsync(tenant, member.UserName);
        using var viewerSession = await _host.CreateClientAsync(tenant, viewer.UserName);
        var memberTab = await GetAsync(memberSession, $"Admin/projects/detail/{project.ItemId}?tab=tasks");
        var viewerTab = await GetAsync(viewerSession, $"Admin/projects/detail/{project.ItemId}?tab=tasks");
        var form = TestForm.Read((await GetAsync(memberSession, path)).Html, actionContains: null).Fields;
        var viewerPage = await GetAsync(viewerSession, path);
        var viewerPost = await PostAsync(viewerSession, path, With(form, ("StageId", ownStage)));
        var wrongStage = await PostAsync(memberSession, path, With(form, ("StageId", managersOnly)));
        var afterRefusals = await EntriesAsync(tenant, taskId);
        var logged = await PostAsync(memberSession, path, With(form, ("StageId", ownStage)));
        var entry = Assert.Single(await EntriesAsync(tenant, taskId));

        // Assert
        Assert.Contains($"/projects/tasks/{taskId}/time", memberTab.Html, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.OK, viewerTab.Status);
        Assert.DoesNotContain($"/projects/tasks/{taskId}/time", viewerTab.Html, StringComparison.OrdinalIgnoreCase);
        Assert.NotEqual(HttpStatusCode.OK, viewerPage.Status);
        Assert.NotEqual(HttpStatusCode.OK, viewerPost.Status);
        Assert.DoesNotContain("tab=tasks", viewerPost.Location ?? string.Empty, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, wrongStage.Status);
        Assert.Contains("Choose one of your stages.", wrongStage.Html, StringComparison.Ordinal);
        Assert.Empty(afterRefusals);
        Assert.Equal(HttpStatusCode.Redirect, logged.Status);
        Assert.Equal((member.UserId, ownStage), (entry.UserId, entry.StageId));
    }

    private async Task<(HttpStatusCode Status, string Html, string Location)> SaveProjectAsync(TestTenant tenant, string userName, string projectId, string accountId, string agreementId)
    {
        using var session = await _host.CreateClientAsync(tenant, userName);
        var page = await GetAsync(session, $"Admin/projects/detail/{projectId}/edit");

        Assert.Equal(HttpStatusCode.OK, page.Status);

        var form = TestForm.Read(page.Html, actionContains: null);

        // The pickers write their hidden fields with a script; a browser posts them with the form.
        var prefix = form.Fields.Single(field => field.Key.EndsWith(".BillingMethod", StringComparison.Ordinal)).Key[..^nameof(Project.BillingMethod).Length];
        var saved = await PostAsync(session, $"Admin/projects/detail/{projectId}/edit", With(form.Fields, (prefix + nameof(Project.AccountId), accountId), (prefix + nameof(Project.AgreementId), agreementId)));

        return (saved.Status, WebUtility.HtmlDecode(saved.Html), saved.Location);
    }

    private static async Task<(HttpStatusCode Status, string Html)> GetAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);

        return (response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    private static async Task<(HttpStatusCode Status, string Html, string Location)> PostAsync(HttpClient client, string path, IEnumerable<KeyValuePair<string, string>> fields)
    {
        using var content = new FormUrlEncodedContent(fields);
        using var response = await client.PostAsync(path, content, TestContext.Current.CancellationToken);

        return (response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), response.Headers.Location?.ToString());
    }

    private static List<KeyValuePair<string, string>> With(IEnumerable<KeyValuePair<string, string>> fields, params (string Name, string Value)[] changed)
        => [.. fields.Where(field => !changed.Any(change => change.Name == field.Key)), .. changed.Select(change => new KeyValuePair<string, string>(change.Name, change.Value))];

    private static KeyValuePair<string, string> Token(string html)
        => TestForm.Read(html, actionContains: null).Fields.First(field => field.Key == "__RequestVerificationToken");

    private static string Error(IResult result, string field)
        => Assert.Single(Assert.IsType<ValidationProblem>(result).ProblemDetails.Errors[field]);

    private static Task<Results<Created<ProjectApiModel>, ProblemHttpResult, ValidationProblem>> CreateAsync(HttpContext context, IServiceProvider services, ProjectApiCreateRequest request)
        => ProjectsApiEndpoints.CreateAsync(request, context, services.GetRequiredService<IAuthorizationService>(), services.GetRequiredService<IProjectAccessService>(), services.GetRequiredService<ICatalogManager<Project>>(), services.GetRequiredService<IProjectService>(), services.GetRequiredService<ILocalClock>(), services);

    private static Task<Results<Ok<ProjectApiModel>, ProblemHttpResult, ValidationProblem>> UpdateAsync(HttpContext context, IServiceProvider services, string projectId, ProjectApiUpdateRequest request)
        => ProjectsApiEndpoints.UpdateAsync(projectId, request, context, services.GetRequiredService<IProjectAccessService>(), services.GetRequiredService<ProjectStore>(), services.GetRequiredService<IProjectService>(), services.GetRequiredService<IProjectScheduleService>(), services.GetRequiredService<ProjectReferenceCheck>());

    // Runs an endpoint in the tenant's scope as a request of the user would.
    private Task<T> CallAsync<T>(TestTenant tenant, string userName, Func<HttpContext, IServiceProvider, Task<T>> call)
        => _host.InTenantAsync(tenant, async services =>
        {
            var context = services.GetRequiredService<IHttpContextAccessor>().HttpContext;

            context.User = await PrincipalAsync(services, userName);

            return await call(context, services);
        });

    private static async Task<ClaimsPrincipal> PrincipalAsync(IServiceProvider services, string userName)
        => await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(userName));

    // A user with a role of their own that has the permissions.
    private Task<User> UserAsync(TestTenant tenant, string name, params string[] permissions)
        => _host.InTenantAsync(tenant, async services =>
        {
            var role = await services.GetRequiredService<RoleManager<IRole>>().CreateAsync(new Role { RoleName = "Role of " + name, RoleClaims = [.. permissions.Select(permission => RoleClaim.Create(permission))] });
            Assert.True(role.Succeeded, string.Join(" ", role.Errors.Select(error => error.Description)));

            var users = services.GetRequiredService<UserManager<IUser>>();
            var created = await users.CreateAsync(new User { UserName = name, Email = $"{name}@example.com", EmailConfirmed = true, RoleNames = ["Role of " + name] }, TestSiteLogin.Password);
            Assert.True(created.Succeeded, string.Join(" ", created.Errors.Select(error => error.Description)));

            return (User)await users.FindByNameAsync(name);
        });

    private Task<string> AccountAsync(TestTenant tenant, string name, User administrator = null)
        => _host.InTenantAsync(tenant, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var account = await contentManager.NewAsync(AccountsConstants.ContentTypes.Account);

            account.DisplayText = name;

            if (administrator is not null)
            {
                account.Alter<AccountMembersPart>(part => part.Members = [new AccountMember { UserId = administrator.UserId, UserName = administrator.UserName, Email = administrator.Email, Role = AccountMemberRole.Admin }]);
            }

            await contentManager.CreateAsync(account, VersionOptions.Published);

            return account.ContentItemId;
        });

    private Task<string> AgreementAsync(TestTenant tenant, string accountId, string name)
        => _host.InTenantAsync(tenant, async services =>
        {
            var agreements = services.GetRequiredService<IAgreementManager>();
            var agreement = await agreements.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            agreement.Name = name;
            agreement.AccountId = accountId;
            agreement.Kind = AgreementKinds.BlockHours;
            agreement.Currency = "USD";
            agreement.Status = AgreementStatus.Active;
            agreement.TimeZoneId = "UTC";
            agreement.StartDate = new DateOnly(2026, 1, 1);
            await agreements.CreateAsync(agreement, TestContext.Current.CancellationToken);

            return agreement.ItemId;
        });

    private Task<Project> ProjectAsync(TestTenant tenant, Action<Project> configure = null)
        => _host.InTenantAsync(tenant, async services =>
        {
            var project = await services.GetRequiredService<ICatalogManager<Project>>().NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            project.Name = "Office move";
            project.StartDate = new DateOnly(2027, 1, 4);
            project.Currency = "USD";
            configure?.Invoke(project);

            var result = await services.GetRequiredService<IProjectService>().CreateAsync(project, TestContext.Current.CancellationToken);

            Assert.True(result.Succeeded, string.Join(" ", result.Errors));

            return result.Value;
        });

    private Task<string> TaskAsync(TestTenant tenant, string projectId)
        => _host.InTenantAsync(tenant, async services =>
        {
            var task = await services.GetRequiredService<ICatalogManager<ProjectTask>>().NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            task.ProjectId = projectId;
            task.Title = "Pack the server room";
            task.DurationMinutes = 480;

            var result = await services.GetRequiredService<IProjectTaskService>().CreateAsync(task, TestContext.Current.CancellationToken);

            Assert.True(result.Succeeded, string.Join(" ", result.Errors));

            return result.Value.ItemId;
        });

    private Task<string> StageAsync(TestTenant tenant, string name, bool selfService)
        => _host.InTenantAsync(tenant, async services =>
        {
            var stages = services.GetRequiredService<ITimeStageManager>();
            var stage = await stages.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            stage.Name = name;
            stage.SelfService = selfService;
            await stages.CreateAsync(stage, TestContext.Current.CancellationToken);

            return stage.ItemId;
        });

    private Task<IReadOnlyList<TimeEntry>> EntriesAsync(TestTenant tenant, string taskId)
        => _host.InTenantAsync(tenant, services => services.GetRequiredService<ITimeTrackerService>().ListAsync(new TimeEntryQuery { Source = ProjectsConstants.TimeSource, SourceRefs = [ProjectTime.SourceRefOf(taskId)] }, TestContext.Current.CancellationToken));

    private Task PolicyAsync(TestTenant tenant, User approver)
        => _host.InTenantAsync(tenant, async services =>
        {
            var policies = services.GetRequiredService<INamedCatalogManager<ApprovalPolicy>>();
            var policy = await policies.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            policy.Name = "ChangeOrders";
            policy.Title = "Change orders";
            policy.Type = ProjectsConstants.ApprovalTypes.ChangeOrder;
            policy.Approvers = [new ApproverRule { Kind = ApproverRuleKinds.Users, Value = approver.UserId }];
            await policies.CreateAsync(policy, TestContext.Current.CancellationToken);
        });

    private async Task<ChangeOrder> SubmittedAsync(TestTenant tenant, string projectId, string authorId)
    {
        var changeOrder = await DraftAsync(tenant, projectId, authorId);

        await SubmitAsync(tenant, changeOrder.ItemId);

        return changeOrder;
    }

    private Task<ChangeOrder> DraftAsync(TestTenant tenant, string projectId, string authorId)
        => _host.InTenantAsync(tenant, async services =>
        {
            var item = await services.GetRequiredService<ICatalogManager<ChangeOrder>>().NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            item.ProjectId = projectId;
            item.Title = "Extra cabling";
            item.Category = ProjectCostCategory.Labor;
            item.EffortDeltaMinutes = 120;
            item.AmountDelta = 250m;
            item.OwnerId = authorId;

            var created = await services.GetRequiredService<IChangeOrderService>().CreateAsync(item, TestContext.Current.CancellationToken);

            Assert.True(created.Succeeded, string.Join(" ", created.Errors));

            return created.Value;
        });

    private Task SubmitAsync(TestTenant tenant, string changeOrderId)
        => _host.InTenantAsync(tenant, async services =>
        {
            var submitted = await services.GetRequiredService<IChangeOrderService>().SubmitAsync(changeOrderId, null, TestContext.Current.CancellationToken);

            Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));
        });

    private Task<ProjectResult<ChangeOrder>> ApproveAsync(TestTenant tenant, string changeOrderId)
        => _host.InTenantAsync(tenant, services => services.GetRequiredService<IChangeOrderService>().ApproveAsync(changeOrderId, null, "Workflow", null, TestContext.Current.CancellationToken));

    private async Task<ApprovalRequest> PendingAsync(TestTenant tenant, string changeOrderId)
    {
        var pending = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IApprovalRequestManager>().FindPendingAsync(ProjectsConstants.ApprovalTypes.ChangeOrder, changeOrderId, cancellationToken: TestContext.Current.CancellationToken));

        Assert.NotNull(pending);

        return pending;
    }

    private Task<Project> FindProjectAsync(TestTenant tenant, string projectId)
        => _host.InTenantAsync(tenant, services => services.GetRequiredService<IProjectService>().FindAsync(projectId, TestContext.Current.CancellationToken));

    private Task<ChangeOrder> FindChangeOrderAsync(TestTenant tenant, string changeOrderId)
        => _host.InTenantAsync(tenant, services => services.GetRequiredService<ChangeOrderStore>().FindByIdAsync(changeOrderId, TestContext.Current.CancellationToken).AsTask());

    // Gives each setting of a workflow task as it is written, without running Liquid.
    private sealed class PlainExpressions : IWorkflowExpressionEvaluator
    {
        public Task<T> EvaluateAsync<T>(WorkflowExpression<T> expression, WorkflowExecutionContext workflowContext, TextEncoder encoder)
            => Task.FromResult((T)(object)expression.Expression);
    }
}
