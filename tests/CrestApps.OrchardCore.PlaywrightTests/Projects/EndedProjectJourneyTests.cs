using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Projects;

/// <summary>
/// What a project leaves behind: a task with time logged on it isn't deleted and says why, and a cancelled project's
/// change order is a draft again, its approval request withdrawn, with nothing left to decide on the project's page or in
/// the customer's portal.
/// </summary>
public sealed class EndedProjectJourneyTests
{
    private readonly SiteFixture _site;

    public EndedProjectJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports
        => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task TaskWithLoggedTime_IsNotDeleted_AndSaysWhy(string viewportName)
    {
        // Arrange
        await using var admin = await _site.OpenAsync(Viewport.Named(viewportName));
        var world = await SeedAsync();
        await LogTimeAsync(world.TaskId);

        // Act
        await OpenAsync(admin, $"Admin/projects/detail/{world.ProjectId}?tab=tasks");
        await ChooseAsync(admin, world.TaskTitle, "Delete");

        // Assert
        await Assertions.Expect(admin.Page.GetByText("Time is logged on it. Cancel it instead.")).ToBeVisibleAsync();
        await admin.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Assertions.Expect(Row(admin, world.TaskTitle)).ToBeVisibleAsync();
        await CheckAsync(admin, "project-task-in-use");
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task CancelledProject_LeavesNoChangeOrderToDecide(string viewportName)
    {
        // Arrange: a change order whose approval request is pending.
        var viewport = Viewport.Named(viewportName);
        await using var admin = await _site.OpenAsync(viewport);
        var world = await SeedAsync();
        var requestId = (await PendingAsync(world.ChangeOrderId))?.ItemId;

        // Act
        await OpenAsync(admin, $"Admin/projects/detail/{world.ProjectId}");
        await admin.Page.GetByRole(AriaRole.Button, new() { Name = "Change status" }).ClickAsync();
        await admin.Page.GetByRole(AriaRole.Link, new() { Name = "Cancel project", Exact = true }).ClickAsync();
        await ConfirmAsync(admin);

        // Assert: the project's page shows a draft that can only be deleted.
        await OpenAsync(admin, $"Admin/projects/detail/{world.ProjectId}?tab=changes");
        var row = Row(admin, "Extra cabling");
        await Assertions.Expect(row).ToContainTextAsync("Draft");
        var offered = await row.Locator(".dropdown-menu a").AllTextContentsAsync();
        await CheckAsync(admin, "project-cancelled-change-order");
        var pending = await PendingAsync(world.ChangeOrderId);
        var request = await InTenantAsync(services => services.GetRequiredService<IApprovalRequestManager>().FindByIdAsync(requestId, TestContext.Current.CancellationToken).AsTask());

        Assert.NotNull(requestId);
        Assert.Equal(["Delete"], offered.Select(text => text.Trim()));
        Assert.Null(pending);
        Assert.Equal(ApprovalStatus.Canceled, request.Status);

        // The customer, who administers the account, has nothing to decide either.
        await using var customer = await _site.OpenAsync(viewport, signedIn: false);
        await customer.SignInAsync(world.CustomerName, TestSiteLogin.Password);
        await OpenAsync(customer, $"account/projects/{world.ProjectId}");
        await Assertions.Expect(customer.Page.Locator("button[name='approve'], .portal-waiting-for-review")).ToHaveCountAsync(0);
        await CheckAsync(customer, "portal-cancelled-project");
    }

    private static ILocator Row(SitePage page, string text)
        => page.Page.Locator("li, tr").Filter(new() { HasText = text }).Last;

    private static async Task ChooseAsync(SitePage page, string row, string item)
    {
        await Row(page, row).Locator("[data-bs-toggle='dropdown']").Last.ClickAsync();
        await Row(page, row).GetByRole(AriaRole.Link, new() { Name = item, Exact = true }).ClickAsync();
        await ConfirmAsync(page);
    }

    private static async Task ConfirmAsync(SitePage page)
    {
        await page.Page.Locator(".modal.show #modalOkButton").ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    private static async Task OpenAsync(SitePage page, string path)
    {
        var response = await page.GotoAsync(path);

        Assert.True(response?.Ok, $"{path} answered {response?.Status}.");
    }

    private static async Task CheckAsync(SitePage page, string name)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(name);

        PageAssert.NoFindings(name, page, accessibility, ux);
    }

    private Task<T> InTenantAsync<T>(Func<IServiceProvider, Task<T>> work)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, work);

    private Task<ApprovalRequest> PendingAsync(string changeOrderId)
        => InTenantAsync(services => services.GetRequiredService<IApprovalRequestManager>().FindPendingAsync(ProjectsConstants.ApprovalTypes.ChangeOrder, changeOrderId, cancellationToken: TestContext.Current.CancellationToken));

    private Task<bool> LogTimeAsync(string taskId)
        => InTenantAsync(async services =>
        {
            var token = TestContext.Current.CancellationToken;
            var stages = services.GetRequiredService<ITimeStageManager>();
            var stage = await stages.NewAsync(cancellationToken: token);
            stage.Name = "Project work " + taskId;
            await stages.CreateAsync(stage, token);

            var start = DateTime.UtcNow.Date.AddDays(-2).AddHours(18);
            var added = await services.GetRequiredService<ITimeTrackerService>().AddAsync(
                new TimeEntry { UserId = "journey-" + taskId, UserName = "Pat", StageId = stage.ItemId, Source = ProjectsConstants.TimeSource, SourceRef = ProjectTime.SourceRefOf(taskId), StartUtc = start, EndUtc = start.AddHours(1) },
                "journey",
                null,
                token);
            Assert.True(added.Succeeded, string.Join(" ", added.Errors));

            return true;
        });

    // A project of an account with a customer who administers it, a task, and a change order that waits in Approvals.
    private async Task<World> SeedAsync()
    {
        if (_site.Host is null)
        {
            Assert.Skip("The journey makes its project and people on the hosted site.");
        }

        await _site.Host.EnableFeaturesAsync(
            ShellSettings.DefaultShellName,
            AccountsConstants.MembersFeature,
            ApprovalsConstants.Features.Approvals,
            TimeTrackerConstants.Features.TimeTracker,
            ProjectsConstants.Features.Projects,
            ProjectsConstants.Features.Portal);

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var world = new World { CustomerName = "ended" + suffix, TaskTitle = "Pack the server room " + suffix };
        var token = TestContext.Current.CancellationToken;
        var accountId = await InTenantAsync(async services =>
        {
            var customerId = await OrchardTestHost.CreateUserAsync(services, world.CustomerName);
            var contentManager = services.GetRequiredService<IContentManager>();
            var account = await contentManager.NewAsync(AccountsConstants.ContentTypes.Account);

            account.DisplayText = "Contoso " + suffix;
            account.Apply(new AccountMembersPart
            {
                Members = [new AccountMember { UserId = customerId, UserName = world.CustomerName, Email = world.CustomerName + "@example.com", Role = AccountMemberRole.Admin }],
            });
            await contentManager.CreateAsync(account, VersionOptions.Published);

            // One policy serves every journey on this site.
            var policies = services.GetRequiredService<INamedCatalogManager<ApprovalPolicy>>();

            if (!(await policies.GetAllAsync(token)).Any(policy => policy.Serves(ProjectsConstants.ApprovalTypes.ChangeOrder)))
            {
                var policy = await policies.NewAsync(cancellationToken: token);
                policy.Name = "JourneyChangeOrders";
                policy.Title = "Change orders";
                policy.Type = ProjectsConstants.ApprovalTypes.ChangeOrder;
                policy.Approvers = [new ApproverRule { Kind = ApproverRuleKinds.Permission, Value = ProjectsPermissions.ApproveChangeOrders.Name }];
                await policies.CreateAsync(policy, token);
            }

            return account.ContentItemId;
        });

        await InTenantAsync(async services =>
        {
            var project = await services.GetRequiredService<ICatalogManager<Project>>().NewAsync(cancellationToken: token);
            project.Name = "Office move " + suffix;
            project.AccountId = accountId;
            project.StartDate = new DateOnly(2027, 1, 4);
            project.Currency = "USD";
            var createdProject = await services.GetRequiredService<IProjectService>().CreateAsync(project, token);
            Assert.True(createdProject.Succeeded, string.Join(" ", createdProject.Errors));
            world.ProjectId = createdProject.Value.ItemId;

            var task = await services.GetRequiredService<ICatalogManager<ProjectTask>>().NewAsync(cancellationToken: token);
            task.ProjectId = world.ProjectId;
            task.Title = world.TaskTitle;
            task.DurationMinutes = 480;
            var createdTask = await services.GetRequiredService<IProjectTaskService>().CreateAsync(task, token);
            Assert.True(createdTask.Succeeded, string.Join(" ", createdTask.Errors));
            world.TaskId = createdTask.Value.ItemId;

            var changeOrders = services.GetRequiredService<IChangeOrderService>();
            var changeOrder = await changeOrders.CreateAsync(new ChangeOrder { ProjectId = world.ProjectId, Title = "Extra cabling", Description = "Two more rooms.", EffortDeltaMinutes = 120, AmountDelta = 250m }, token);
            Assert.True(changeOrder.Succeeded, string.Join(" ", changeOrder.Errors));
            var submitted = await changeOrders.SubmitAsync(changeOrder.Value.ItemId, null, token);
            Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));
            world.ChangeOrderId = submitted.Value.ItemId;

            return true;
        });

        return world;
    }

    private sealed class World
    {
        public string CustomerName { get; init; }

        public string TaskTitle { get; init; }

        public string ProjectId { get; set; }

        public string TaskId { get; set; }

        public string ChangeOrderId { get; set; }
    }
}
