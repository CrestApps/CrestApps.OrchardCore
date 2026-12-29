using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell;
using OrchardCore.Security;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.PlaywrightTests.Projects;

/// <summary>
/// The people of a project on its pages: a team member logs time on a task, someone who only views projects isn't offered
/// it, and a change order that waits for its approval request says so, without a way to decide it, on the project's page
/// and in the customer's portal. A change order only its author could approve stays a draft, and an agreement of another
/// account is refused on its field. Every screen is checked in light and dark mode, and time is logged and a change order
/// submitted with the keyboard alone.
/// </summary>
public sealed class ProjectTimeAndReviewJourneyTests
{
    private readonly SiteFixture _site;

    public ProjectTimeAndReviewJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports
        => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task TeamMember_LogsTimeOnATask_AndAViewerIsNotOfferedIt(string viewportName)
    {
        // Arrange
        var viewport = Viewport.Named(viewportName);
        await using var member = await _site.OpenAsync(viewport, signedIn: false);
        var world = await SeedAsync();

        // Act: the member opens the task's menu and logs an hour.
        await member.SignInAsync(world.MemberName, TestSiteLogin.Password);
        await OpenAsync(member, $"Admin/projects/detail/{world.ProjectId}?tab=tasks");
        await CheckAsync(member, "Admin/projects/detail (tasks)", "project-tasks-member");
        await OpenMenuByKeyboardAsync(member, world.TaskTitle);
        await member.ScreenshotAsync("project-task-menu-member");
        await ChooseByKeyboardAsync(member, member.Page.GetByRole(AriaRole.Link, new() { Name = "Log time", Exact = true }));
        await member.Page.WaitForURLAsync(url => url.Contains($"/projects/tasks/{world.TaskId}/time", StringComparison.OrdinalIgnoreCase));
        await member.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var offered = await member.Page.Locator("select[name='StageId'] option").AllInnerTextsAsync();
        await TabToAsync(member, member.Page.Locator("select[name='StageId']"));
        await member.Page.Keyboard.TypeAsync(world.StageName);
        await TabToAsync(member, member.Page.Locator("textarea[name='Note']"));
        await member.Page.Keyboard.TypeAsync("Packed the first rack.");
        await CheckAsync(member, "Admin/projects/tasks/{id}/time", "project-log-time");
        await TabToAsync(member, member.Page.Locator(".action-bar-bottom button[type='submit']"));
        await member.Page.Keyboard.PressAsync("Enter");
        await member.Page.WaitForURLAsync(url => url.Contains("tab=tasks", StringComparison.OrdinalIgnoreCase));
        await member.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Assertions.Expect(member.Page.GetByText("The time has been logged on")).ToBeVisibleAsync();
        await CheckAsync(member, "Admin/projects/detail (time logged)", "project-time-logged");

        // The viewer sees the project and its task, and no way to log time.
        await using var viewer = await _site.OpenAsync(viewport, signedIn: false);
        await viewer.SignInAsync(world.ViewerName, TestSiteLogin.Password);
        await OpenAsync(viewer, $"Admin/projects/detail/{world.ProjectId}?tab=tasks");
        await Assertions.Expect(viewer.Page.GetByText(world.TaskTitle).First).ToBeVisibleAsync();
        var viewerLinks = await viewer.Page.Locator($"a[href*='/projects/tasks/{world.TaskId}/time']").CountAsync();
        await CheckAsync(viewer, "Admin/projects/detail (viewer)", "project-tasks-viewer");
        await OpenMenuAsync(viewer, world.TaskTitle);
        await viewer.ScreenshotAsync("project-task-menu-viewer");
        var entries = await InTenantAsync(services => services.GetRequiredService<ITimeTrackerService>().ListAsync(new TimeEntryQuery { Source = ProjectsConstants.TimeSource, SourceRefs = [ProjectTime.SourceRefOf(world.TaskId)] }, TestContext.Current.CancellationToken));

        // Assert
        Assert.DoesNotContain(world.ManagersStageName, offered);
        var entry = Assert.Single(entries);
        Assert.Equal((world.MemberId, "Packed the first rack."), (entry.UserId, entry.Note));
        Assert.Equal(entry.StartUtc.AddHours(1), entry.EndUtc);
        Assert.Equal(0, viewerLinks);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ChangeOrderUnderReview_SaysSoOnTheProjectAndInThePortal(string viewportName)
    {
        // Arrange
        var viewport = Viewport.Named(viewportName);
        await using var admin = await _site.OpenAsync(viewport);
        var world = await SeedAsync();
        var changesPath = $"Admin/projects/detail/{world.ProjectId}?tab=changes";

        // Act: the project's page, for an administrator who may otherwise decide change orders.
        await OpenAsync(admin, changesPath);
        await Assertions.Expect(admin.Page.GetByText("The change order is waiting in Approvals")).ToBeVisibleAsync();
        var decisions = await admin.Page.Locator("a[href*='/change-orders/'][href$='/approve'], a[href*='/change-orders/'][href$='/reject']").CountAsync();
        var menus = await admin.Page.Locator("form[data-list-management] [data-bs-toggle='dropdown']").CountAsync();
        await CheckAsync(admin, changesPath, "project-change-order-in-review");

        // The customer's portal, for an administrator of the account.
        await using var customer = await _site.OpenAsync(viewport, signedIn: false);
        await customer.SignInAsync(world.CustomerName, TestSiteLogin.Password);
        await OpenAsync(customer, $"account/projects/{world.ProjectId}");
        await Assertions.Expect(customer.Page.Locator(".portal-waiting-for-review")).ToContainTextAsync("Waiting for review");
        var buttons = await customer.Page.Locator(".portal-change-orders button[name='approve']").CountAsync();
        await CheckAsync(customer, "account/projects/{id}", "portal-change-order-in-review");

        // Assert
        Assert.Equal(0, decisions);
        Assert.Equal(0, menus);
        Assert.Equal(0, buttons);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ChangeOrderOnlyItsAuthorCouldApprove_StaysADraftAndSaysWhy(string viewportName)
    {
        // Arrange: a large change order of the administrator's, and a policy for large ones that names only them.
        await using var admin = await _site.OpenAsync(Viewport.Named(viewportName));
        var world = await SeedAsync();
        var title = "Second building " + world.ProjectId;
        var changeOrderId = await InTenantAsync(async services =>
        {
            var token = TestContext.Current.CancellationToken;
            var author = await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(_site.UserName) as User;
            var policies = services.GetRequiredService<INamedCatalogManager<ApprovalPolicy>>();

            if (!(await policies.GetAllAsync(token)).Any(policy => policy.Name == "JourneyLargeChangeOrders"))
            {
                var policy = await policies.NewAsync(cancellationToken: token);
                policy.Name = "JourneyLargeChangeOrders";
                policy.Title = "Large change orders";
                policy.Type = ProjectsConstants.ApprovalTypes.ChangeOrder;
                policy.Order = -10;
                policy.MinimumAmount = 10000m;
                policy.Approvers = [new ApproverRule { Kind = ApproverRuleKinds.Users, Value = author.UserId }];
                await policies.CreateAsync(policy, token);
            }

            var created = await services.GetRequiredService<IChangeOrderService>().CreateAsync(new ChangeOrder { ProjectId = world.ProjectId, Title = title, AmountDelta = 25000m, OwnerId = author.UserId }, token);
            Assert.True(created.Succeeded, string.Join(" ", created.Errors));

            return created.Value.ItemId;
        });

        // Act: it is submitted from its menu and confirmed, with the keyboard alone.
        await OpenAsync(admin, $"Admin/projects/detail/{world.ProjectId}?tab=changes");
        await OpenMenuByKeyboardAsync(admin, title);
        await ChooseByKeyboardAsync(admin, admin.Page.GetByRole(AriaRole.Link, new() { Name = "Submit for approval", Exact = true }));
        await Assertions.Expect(admin.Page.Locator(".modal.show")).ToBeVisibleAsync();
        await TabToAsync(admin, admin.Page.Locator(".modal.show #modalOkButton"));
        await admin.Page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(admin.Page.GetByText("can approve this change order under the approval policy 'Large change orders'")).ToBeVisibleAsync();
        await admin.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await CheckAsync(admin, "Admin/projects/detail (submission refused)", "project-change-order-nobody-approves");
        var changeOrder = await InTenantAsync(services => services.GetRequiredService<ICatalogManager<ChangeOrder>>().FindByIdAsync(changeOrderId, TestContext.Current.CancellationToken).AsTask());

        // Assert
        Assert.Equal((ChangeOrderStatus.Draft, null), (changeOrder.Status, changeOrder.SubmittedUtc));
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AgreementOfAnotherAccount_IsRefusedOnItsField(string viewportName)
    {
        // Arrange
        await using var admin = await _site.OpenAsync(Viewport.Named(viewportName));
        var world = await SeedAsync();
        var agreementId = await InTenantAsync(async services =>
        {
            var agreements = services.GetRequiredService<IAgreementManager>();
            var agreement = await agreements.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            agreement.Name = "Another customer's support";
            agreement.AccountId = "another-account";
            agreement.Kind = AgreementKinds.BlockHours;
            agreement.Currency = "USD";
            agreement.TimeZoneId = "UTC";
            agreement.StartDate = new DateOnly(2026, 1, 1);
            await agreements.CreateAsync(agreement, TestContext.Current.CancellationToken);

            return agreement.ItemId;
        });

        // Act: the form is posted with the other account's agreement in it.
        await OpenAsync(admin, $"Admin/projects/detail/{world.ProjectId}/edit");
        await admin.Page.EvaluateAsync(
            """
            id => {
                const name = 'Project.AgreementId';
                const form = document.querySelector('[name="Project.Name"]').form;
                form.querySelectorAll(`[name="${name}"]`).forEach(field => field.removeAttribute('name'));
                const field = Object.assign(document.createElement('input'), { type: 'hidden', name, value: id });
                form.append(field);
            }
            """,
            agreementId);
        await admin.Page.Locator(".action-bar-bottom button[type='submit']").ClickAsync();
        await admin.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var message = admin.Page.Locator("[data-valmsg-for='Project.AgreementId']");
        await Assertions.Expect(message).ToContainTextAsync("The agreement belongs to another account.");
        await message.ScrollIntoViewIfNeededAsync();
        await CheckAsync(admin, "Admin/projects/detail/{id}/edit", "project-agreement-refused");
        var project = await InTenantAsync(services => services.GetRequiredService<IProjectService>().FindAsync(world.ProjectId, TestContext.Current.CancellationToken));

        // Assert
        Assert.Null(project.AgreementId);
    }

    private static async Task OpenAsync(SitePage page, string path)
    {
        var response = await page.GotoAsync(path);

        Assert.True(response?.Ok, $"{path} answered {response?.Status}.");
    }

    private static async Task OpenMenuAsync(SitePage page, string title)
    {
        var row = page.Page.Locator("li, tr").Filter(new() { HasText = title }).Last;

        await row.Locator("[data-bs-toggle='dropdown']").Last.ClickAsync();
    }

    // Tab reaches the row's menu button, and Enter opens it.
    private static async Task OpenMenuByKeyboardAsync(SitePage page, string title)
    {
        var toggle = page.Page.Locator("li, tr").Filter(new() { HasText = title }).Last.Locator("[data-bs-toggle='dropdown']").Last;

        await TabToAsync(page, toggle);
        await page.Page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(toggle).ToHaveAttributeAsync("aria-expanded", "true");
    }

    // The arrow keys walk through an open menu.
    private static async Task ChooseByKeyboardAsync(SitePage page, ILocator item)
    {
        await PressUntilFocusedAsync(page, "ArrowDown", item, 20);
        await page.Page.Keyboard.PressAsync("Enter");
    }

    private static Task TabToAsync(SitePage page, ILocator target)
        => PressUntilFocusedAsync(page, "Tab", target, 200);

    private static async Task PressUntilFocusedAsync(SitePage page, string key, ILocator target, int most)
    {
        for (var pressed = 0; pressed < most; pressed++)
        {
            await page.Page.Keyboard.PressAsync(key);

            if (await target.EvaluateAsync<bool>("element => element === document.activeElement"))
            {
                return;
            }
        }

        Assert.Fail($"The key {key} never reached {target}.");
    }

    // Nobody here has picked a color mode, so the page follows the browser's.
    private static async Task CheckAsync(SitePage page, string name, string screenshot)
    {
        foreach (var (scheme, mode) in new[] { (ColorScheme.Dark, "dark"), (ColorScheme.Light, "light") })
        {
            await page.Page.EmulateMediaAsync(new() { ColorScheme = scheme });
            await Assertions.Expect(page.Page.Locator("html")).ToHaveAttributeAsync("data-bs-theme", mode);

            // Bootstrap fades its colors, so the check waits until they have settled.
            await page.Page.WaitForTimeoutAsync(500);
            var accessibility = await page.CheckAccessibilityAsync();
            var ux = await page.CheckUxAsync();
            await page.ScreenshotAsync(mode == "light" ? screenshot : $"{screenshot}-{mode}");

            PageAssert.NoFindings($"{name} ({mode})", page, accessibility, ux);
        }
    }

    private Task<T> InTenantAsync<T>(Func<IServiceProvider, Task<T>> work)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, work);

    // A project of an account with a team member, a customer who administers the account, someone who only views projects,
    // a task, two time stages and a change order whose approval request is pending.
    private async Task<World> SeedAsync()
    {
        if (_site.Host is null)
        {
            Assert.Skip("The journey makes its project and people on the hosted site.");
        }

        await _site.Host.EnableFeaturesAsync(
            ShellSettings.DefaultShellName,
            AccountsConstants.MembersFeature,
            AgreementsConstants.Features.Agreements,
            ApprovalsConstants.Features.Approvals,
            TimeTrackerConstants.Features.TimeTracker,
            ProjectsConstants.Features.Projects,
            ProjectsConstants.Features.Portal);

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var world = new World
        {
            MemberName = "team" + suffix,
            ViewerName = "viewer" + suffix,
            CustomerName = "customer" + suffix,
            TaskTitle = "Pack the server room " + suffix,
            StageName = "Project work " + suffix,
            ManagersStageName = "Adjustment " + suffix,
        };
        var token = TestContext.Current.CancellationToken;

        await InTenantAsync(async services =>
        {
            var role = "Projects " + suffix;
            string[] permissions = ["AccessAdminPanel", ProjectsPermissions.ViewAllProjects.Name, TimeTrackerPermissions.TrackOwnTime.Name];
            var created = await services.GetRequiredService<RoleManager<IRole>>().CreateAsync(new Role { RoleName = role, RoleClaims = [.. permissions.Select(permission => RoleClaim.Create(permission))] });

            Assert.True(created.Succeeded, string.Join(" ", created.Errors.Select(error => error.Description)));

            world.MemberId = await OrchardTestHost.CreateUserAsync(services, world.MemberName, role);
            await OrchardTestHost.CreateUserAsync(services, world.ViewerName, role);

            var customerId = await OrchardTestHost.CreateUserAsync(services, world.CustomerName);
            var contentManager = services.GetRequiredService<IContentManager>();
            var account = await contentManager.NewAsync(AccountsConstants.ContentTypes.Account);

            account.DisplayText = "Contoso " + suffix;
            account.Apply(new AccountMembersPart
            {
                Members = [new AccountMember { UserId = customerId, UserName = world.CustomerName, Email = world.CustomerName + "@example.com", Role = AccountMemberRole.Admin }],
            });
            await contentManager.CreateAsync(account, VersionOptions.Published);
            world.AccountId = account.ContentItemId;

            var stages = services.GetRequiredService<ITimeStageManager>();

            foreach (var (name, selfService) in new[] { (world.StageName, true), (world.ManagersStageName, false) })
            {
                var stage = await stages.NewAsync(cancellationToken: token);
                stage.Name = name;
                stage.SelfService = selfService;
                await stages.CreateAsync(stage, token);
            }

            // One policy serves every run of the journey on this site.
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

            return true;
        });

        await InTenantAsync(async services =>
        {
            var project = await services.GetRequiredService<ICatalogManager<Project>>().NewAsync(cancellationToken: token);
            project.Name = "Office move " + suffix;
            project.AccountId = world.AccountId;
            project.StartDate = new DateOnly(2027, 1, 4);
            project.Currency = "USD";
            project.Team = [new ProjectMember { UserId = world.MemberId }];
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

            return true;
        });

        return world;
    }

    private sealed class World
    {
        public string MemberName { get; init; }

        public string MemberId { get; set; }

        public string ViewerName { get; init; }

        public string CustomerName { get; init; }

        public string AccountId { get; set; }

        public string ProjectId { get; set; }

        public string TaskId { get; set; }

        public string TaskTitle { get; init; }

        public string StageName { get; init; }

        public string ManagersStageName { get; init; }
    }
}
