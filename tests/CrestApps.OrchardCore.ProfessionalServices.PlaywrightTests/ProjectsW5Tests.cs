using CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests;

/// <summary>
/// Projects in the browser: the administrator makes a project from the Professional Services recipe's Customer onboarding
/// template on the Projects page, sees its tasks scheduled on the Gantt chart, starts it, achieves its kickoff
/// milestone, captures a baseline and reads its budget; the project's state is then checked in the site.
/// </summary>
public sealed class ProjectsW5Tests
{
    private readonly ProfessionalServicesSiteFixture _site;

    public ProjectsW5Tests(ProfessionalServicesSiteFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task FromTemplate_Scheduled_Started_MilestoneAchieved_Baselined()
    {
        _site.SkipWhenUnavailable();

        await using var context = await _site.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = _site.SiteUrl.ToString() });
        var page = await context.NewPageAsync();
        var name = "Onboarding " + Guid.NewGuid().ToString("n")[..6];

        await SignInAsync(page, _site.UserName, _site.Password);

        // Act 1: a project from the template, on the Projects page.
        var list = await page.GotoAsync("Admin/projects");
        Assert.True(list?.Ok, $"Projects answered {list?.Status}: {await page.Locator("body").InnerTextAsync()}");
        await page.Locator("button:has-text('Add from template')").ClickAsync();
        await page.Locator(".dropdown-menu.show a:has-text('Customer onboarding')").ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        Assert.Contains("Customer onboarding", await page.Locator(".alert-info").InnerTextAsync(), StringComparison.Ordinal);
        await page.Locator("input[name$='Name']").First.FillAsync(name);
        await page.Locator(".action-bar-bottom button:has-text('Save')").ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var overview = await page.Locator("body").InnerTextAsync();

        // Act 2: its tasks and schedule.
        var projectUrl = page.Url.Split('?')[0];
        await page.GotoAsync(projectUrl + "?tab=tasks");
        var tasks = await page.Locator("body").InnerTextAsync();
        await page.GotoAsync(projectUrl + "?tab=schedule");
        var schedule = await page.Locator("body").InnerTextAsync();

        // Act 3: start it from the page.
        await page.GotoAsync(projectUrl);
        await page.Locator("button:has-text('Change status')").ClickAsync();
        await page.Locator(".dropdown-menu.show a:has-text('Active')").ClickAsync();
        await ConfirmAsync(page);
        var started = await page.Locator("body").InnerTextAsync();

        // Act 4: achieve the kickoff milestone and capture a baseline.
        await page.GotoAsync(projectUrl + "?tab=tasks");
        var kickoff = page.Locator(".list-group-item:has-text('Kickoff'), tr:has-text('Kickoff')").First;
        await kickoff.Locator("[data-bs-toggle='dropdown']").First.ClickAsync();
        await kickoff.Locator("a:has-text('Achieve milestone')").ClickAsync();
        await ConfirmAsync(page);
        await page.GotoAsync(projectUrl + "?tab=baselines");
        await page.Locator("button:has-text('Capture baseline')").ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var baselines = await page.Locator("body").InnerTextAsync();
        await page.GotoAsync(projectUrl + "?tab=budget");
        var budget = await page.Locator("body").InnerTextAsync();

        // Assert: on the pages.
        Assert.Contains(name, overview, StringComparison.Ordinal);
        Assert.Contains("Site and asset audit", tasks, StringComparison.Ordinal);
        Assert.Contains("Customer live", tasks, StringComparison.Ordinal);
        Assert.Contains("Handover review", schedule, StringComparison.Ordinal);
        Assert.Contains("Active", started, StringComparison.Ordinal);
        Assert.Contains("Baseline 1", baselines, StringComparison.Ordinal);
        Assert.Contains("Budget", budget, StringComparison.Ordinal);

        // Assert: in the site, when the test hosts it.
        if (_site.Host is not null)
        {
            var state = await _site.Host.InTenantAsync(_site.Tenant, async services =>
            {
                var scope = new ProjectScope { All = true };
                var (projects, _) = await services.GetRequiredService<IProjectService>().PageAsync(scope, new ProjectListQuery { Search = name }, TestContext.Current.CancellationToken);
                var project = Assert.Single(projects);
                var projectTasks = await services.GetRequiredService<IProjectTaskService>().GetForProjectAsync(project.ItemId, TestContext.Current.CancellationToken);

                return (project, projectTasks);
            });

            Assert.Equal(ProjectStatus.Active, state.project.Status);
            Assert.Single(state.project.Baselines);
            Assert.Equal(6, state.projectTasks.Count);
            Assert.NotNull(state.projectTasks.Single(task => task.Title == "Kickoff").AchievedUtc);
            Assert.All(state.projectTasks, task => Assert.NotNull(task.StartUtc));
        }
    }

    // The admin's confirmation dialog of a link that posts.
    private static async Task ConfirmAsync(IPage page)
    {
        var confirm = page.Locator(".modal.show .modal-footer button.btn-primary, .modal.show .modal-footer button.btn-danger, .modal.show #modalOkButton").First;

        await confirm.WaitForAsync(new LocatorWaitForOptions { Timeout = 10_000 });
        await confirm.ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    private static async Task SignInAsync(IPage page, string userName, string password)
    {
        await page.GotoAsync("Login");
        await page.Locator("input[name='LoginForm.UserName']").FillAsync(userName);
        await page.Locator("input[name='LoginForm.Password']").FillAsync(password);
        await page.Locator("form:has(input[name='LoginForm.UserName']) button[type='submit']").First.ClickAsync();
        await page.WaitForURLAsync(url => !url.Contains("/Login", StringComparison.OrdinalIgnoreCase));
    }
}
