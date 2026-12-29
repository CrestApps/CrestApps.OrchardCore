using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Invoicing;

/// <summary>
/// A person worked for two customers: a draft invoice of one is offered only the time on that customer's project, and adds
/// it.
/// </summary>
public sealed class UnbilledTimeJourneyTests
{
    private const string OwnWork = "Moved the servers";
    private const string OtherWork = "Wired the other office";

    private readonly SiteFixture _site;

    public UnbilledTimeJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports
        => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task TimeOnAnotherCustomersProject_IsNotOfferedToTheInvoice(string viewportName)
    {
        // Arrange
        if (_site.Host is null)
        {
            Assert.Skip("The journey seeds its invoice and time in the hosted site.");
        }

        await using var admin = await _site.OpenAsync(Viewport.Named(viewportName));
        await _site.Host.EnableFeaturesAsync(
            ShellSettings.DefaultShellName,
            AccountsConstants.Feature,
            TimeTrackerConstants.Features.TimeTracker,
            ProjectsConstants.Features.Projects,
            InvoicingConstants.Features.Billing);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var userId = "worker-" + suffix;
        var day = DateTime.UtcNow.Date.AddDays(-2);
        var stageId = await InTenantAsync(async services =>
        {
            var stages = services.GetRequiredService<ITimeStageManager>();
            var stage = await stages.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            stage.Name = "Site work " + suffix;
            await stages.CreateAsync(stage, TestContext.Current.CancellationToken);

            return stage.ItemId;
        });
        var accountId = await SeedTimeAsync("Contoso " + suffix, userId, stageId, OwnWork, day.AddHours(17));
        await SeedTimeAsync("Northwind " + suffix, userId, stageId, OtherWork, day.AddHours(20));
        var invoiceId = await InTenantAsync(async services =>
        {
            var manager = services.GetRequiredService<IInvoiceManager>();
            var invoice = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            invoice.Currency = "USD";
            invoice.BillTo = new DocumentParty { Party = new PartyRef(PartyKinds.Account, accountId), Contact = new ContactInfo { Name = "Contoso " + suffix, Email = "ap@example.com" } };
            await manager.CreateAsync(invoice, TestContext.Current.CancellationToken);

            return invoice.ItemId;
        });

        // Act
        var response = await admin.GotoAsync($"Admin/invoices/Detail/{invoiceId}?timeUser={userId}&timeFrom={day.AddDays(-1):yyyy-MM-dd}&timeThrough={day.AddDays(1):yyyy-MM-dd}&timeRate=120");
        Assert.True(response?.Ok, $"The invoice answered {response?.Status}.");
        var offered = admin.Page.Locator("input[type='checkbox'][name='ids'][id^='time-']");
        await Assertions.Expect(offered).ToHaveCountAsync(1);
        await admin.Page.GetByRole(AriaRole.Button, new() { Name = "Add the time chosen" }).ScrollIntoViewIfNeededAsync();
        await CheckAsync(admin, "invoice-unbilled-time-of-its-customer");
        await admin.Page.GetByRole(AriaRole.Button, new() { Name = "Add the time chosen" }).ClickAsync();
        await admin.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var entries = await InTenantAsync(services => services.GetRequiredService<ITimeTrackerService>().ListAsync(new TimeEntryQuery { UserIds = [userId] }, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal([(OwnWork, invoiceId), (OtherWork, null)], entries.OrderBy(entry => entry.StartUtc).Select(entry => (entry.Note, entry.BilledInvoiceId)));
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

    // An account with a project whose task the person worked an hour on.
    private Task<string> SeedTimeAsync(string name, string userId, string stageId, string note, DateTime start)
        => InTenantAsync(async services =>
        {
            var token = TestContext.Current.CancellationToken;
            var contentManager = services.GetRequiredService<IContentManager>();
            var account = await contentManager.NewAsync(AccountsConstants.ContentTypes.Account);
            account.DisplayText = name;
            await contentManager.CreateAsync(account, VersionOptions.Published);

            var project = await services.GetRequiredService<ICatalogManager<Project>>().NewAsync(cancellationToken: token);
            project.Name = "Move of " + name;
            project.AccountId = account.ContentItemId;
            project.StartDate = new DateOnly(2027, 1, 4);
            project.Currency = "USD";
            var createdProject = await services.GetRequiredService<IProjectService>().CreateAsync(project, token);
            Assert.True(createdProject.Succeeded, string.Join(" ", createdProject.Errors));

            var task = await services.GetRequiredService<ICatalogManager<ProjectTask>>().NewAsync(cancellationToken: token);
            task.ProjectId = createdProject.Value.ItemId;
            task.Title = note;
            task.DurationMinutes = 480;
            var createdTask = await services.GetRequiredService<IProjectTaskService>().CreateAsync(task, token);
            Assert.True(createdTask.Succeeded, string.Join(" ", createdTask.Errors));

            var added = await services.GetRequiredService<ITimeTrackerService>().AddAsync(
                new TimeEntry { UserId = userId, UserName = "Pat", StageId = stageId, Source = ProjectsConstants.TimeSource, SourceRef = ProjectTime.SourceRefOf(createdTask.Value.ItemId), Note = note, StartUtc = start, EndUtc = start.AddHours(1) },
                "journey",
                null,
                token);
            Assert.True(added.Succeeded, string.Join(" ", added.Errors));

            return account.ContentItemId;
        });
}
