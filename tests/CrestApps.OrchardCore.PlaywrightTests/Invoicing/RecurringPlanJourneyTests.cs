using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Invoicing;

/// <summary>
/// Recurring invoices: the editor says beside the customer what is wrong with it, and a paused plan says whether resuming
/// it leaves out invoices.
/// </summary>
public sealed class RecurringPlanJourneyTests
{
    private readonly SiteFixture _site;

    public RecurringPlanJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ACustomerThatIsNotOnTheList_IsRefusedBesideTheField(string viewportName)
    {
        // Arrange
        await using var admin = await OpenAsync(viewportName);
        await GotoAsync(admin, "Admin/recurring-invoices/Create");

        // Act: a page that was open for long posts a customer that is gone.
        await admin.Page.GetByLabel("Name", new() { Exact = true }).FillAsync("Monthly hosting");
        await admin.Page.EvaluateAsync("""
            () => {
                const input = document.createElement('input');
                input.type = 'hidden';
                input.name = 'BillTo';
                input.value = 'gone';
                document.querySelector('.action-bar-bottom').closest('form').prepend(input);
            }
            """);
        await admin.Page.Locator(".action-bar-bottom button[value='save']").ClickAsync();
        await admin.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Assert
        var message = admin.Page.Locator("[data-valmsg-for='BillTo']");
        await Assertions.Expect(message).ToHaveTextAsync("Pick who the plan bills from the list.");
        await message.ScrollIntoViewIfNeededAsync();
        await CheckAsync(admin, "Recurring invoice customer", "Recurring-invoice-customer-refused");
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task APausedPlan_SaysWhetherResumingLeavesInvoicesOut(string viewportName)
    {
        // Arrange
        await using var admin = await OpenAsync(viewportName);

        if (_site.Host is null)
        {
            Assert.Skip("The journey makes its plans on the hosted site.");
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var upToDate = await CreatePausedPlanAsync(today.AddDays(10));
        var behind = await CreatePausedPlanAsync(today.AddMonths(-2));

        // Act and assert: nothing was missed.
        await GotoAsync(admin, $"Admin/recurring-invoices/Detail/{upToDate}");
        var resume = admin.Page.GetByRole(AriaRole.Button, new() { Name = "Resume", Exact = true });
        await Assertions.Expect(resume).ToBeVisibleAsync();
        await resume.ScrollIntoViewIfNeededAsync();
        await CheckAsync(admin, "Recurring invoice detail", "Recurring-invoice-resume");

        // Act and assert: two invoices were missed, and they stay out.
        await GotoAsync(admin, $"Admin/recurring-invoices/Detail/{behind}");
        var resumeFromToday = admin.Page.GetByRole(AriaRole.Button, new() { Name = "Resume from today", Exact = true });
        await resumeFromToday.ScrollIntoViewIfNeededAsync();
        await CheckAsync(admin, "Recurring invoice detail", "Recurring-invoice-resume-from-today");
        await resumeFromToday.ClickAsync();
        await admin.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        await Assertions.Expect(admin.Page.GetByRole(AriaRole.Button, new() { Name = "Pause", Exact = true })).ToBeVisibleAsync();
        var resumed = await _site.Host.InTenantAsync(
            ShellSettings.DefaultShellName,
            async services => await services.GetRequiredService<IRecurringPlanManager>().FindByIdAsync(behind, TestContext.Current.CancellationToken));
        Assert.True(resumed.NextRunDate >= today.AddDays(-1), $"The plan runs next on {resumed.NextRunDate}.");
        Assert.Equal(0, resumed.RunCount);
    }

    private Task<string> CreatePausedPlanAsync(DateOnly start)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var manager = services.GetRequiredService<IRecurringPlanManager>();
            var plan = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            plan.Name = "Monthly hosting";
            plan.Rule = "FREQ=MONTHLY";
            plan.StartDate = start;
            plan.NextRunDate = start;
            plan.Mode = RecurringPlanMode.Draft;
            plan.Status = RecurringPlanStatus.Paused;
            plan.Currency = "USD";
            plan.BillTo = new DocumentParty { Contact = new ContactInfo { Name = "Fabrikam", Email = "billing@example.com" } };
            plan.Lines.Add(new DocumentLine { Id = "line-1", Name = "Hosting", Quantity = 1m, UnitPrice = 100m });

            await manager.CreateAsync(plan, TestContext.Current.CancellationToken);

            return plan.ItemId;
        });

    private async Task<SitePage> OpenAsync(string viewportName)
    {
        var admin = await _site.OpenAsync(Viewport.Named(viewportName));

        if (_site.Host is not null)
        {
            await _site.Host.EnableFeaturesAsync(ShellSettings.DefaultShellName, InvoicingConstants.Features.Recurring);
        }

        return admin;
    }

    private static async Task GotoAsync(SitePage page, string path)
    {
        var response = await page.GotoAsync(path);
        Assert.True(response?.Ok, $"{path} answered {response?.Status}.");
    }

    private static async Task CheckAsync(SitePage page, string name, string screenshot)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(screenshot);

        PageAssert.NoFindings(name, page, accessibility, ux);
    }
}
