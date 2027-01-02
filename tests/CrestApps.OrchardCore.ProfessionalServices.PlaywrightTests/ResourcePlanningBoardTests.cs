using CrestApps.Core.Services;
using CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests;

/// <summary>
/// The planning board in the browser: the administrator opens Workforce > Resource Planning, finds a
/// person on a 40-hour contract with their week's capacity, books two tentative hours a day from the person's cell,
/// and comes back to the board with the hours counted; the allocation is then checked in the site.
/// </summary>
public sealed class ResourcePlanningBoardTests
{
    private readonly ProfessionalServicesSiteFixture _site;

    public ResourcePlanningBoardTests(ProfessionalServicesSiteFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task Board_PersonsWeek_BookFromTheCell_HoursCounted()
    {
        _site.SkipWhenUnavailable();

        var name = "Planner " + Guid.NewGuid().ToString("n")[..6];
        var staffMemberId = _site.IsHosted ? await PersonAsync(name) : null;

        await using var context = await _site.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = _site.SiteUrl.ToString() });
        var page = await context.NewPageAsync();

        await SignInAsync(page, _site.UserName, _site.Password);

        // Act 1: the board, by week, four weeks.
        var board = await page.GotoAsync("Admin/resource-planning?Weeks=4&Granularity=Week");
        Assert.True(board?.Ok, $"The board answered {board?.Status}: {await page.Locator("body").InnerTextAsync()}");
        var text = await page.Locator("body").InnerTextAsync();

        if (staffMemberId is null)
        {
            // A running site: the page and its two tables are enough.
            Assert.Contains("People", text, StringComparison.Ordinal);
            Assert.Contains("Role demand", text, StringComparison.Ordinal);

            return;
        }

        var row = page.Locator($"tr[data-person='{staffMemberId}']");
        var firstWeek = row.Locator("td").First;
        var before = (await firstWeek.Locator("span").First.InnerTextAsync()).Trim();

        // Act 2: book two tentative hours a day from the person's first week.
        await firstWeek.Locator("a[title='Book hours']").ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await page.Locator("input[name$='HoursPerDay']").FillAsync("2");
        await page.Locator("select[name$='.Kind']").SelectOptionAsync(nameof(AllocationKind.Soft));
        await page.Locator(".action-bar-bottom button:has-text('Save')").ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var after = (await page.Locator($"tr[data-person='{staffMemberId}'] td").First.Locator("span").First.InnerTextAsync()).Trim();

        // Assert: on the board.
        Assert.Contains(name, text, StringComparison.Ordinal);
        Assert.Equal("0 / 40", before);
        Assert.EndsWith(" / 40", after, StringComparison.Ordinal);
        Assert.NotEqual("0 / 40", after);

        // Assert: in the site.
        var allocations = await _site.InSiteAsync(async services => (await services.GetRequiredService<ICatalogManager<Allocation>>().GetAllAsync(TestContext.Current.CancellationToken))
            .Where(allocation => allocation.StaffMemberId == staffMemberId)
            .ToList());
        var allocation = Assert.Single(allocations);

        Assert.Equal((AllocationKind.Soft, 120, AllocationStatus.Active), (allocation.Kind, allocation.MinutesPerDay ?? 0, allocation.Status));
    }

    // A person on a 40-hour contract, without a user account, in the hosted site.
    private Task<string> PersonAsync(string name)
        => _site.InSiteAsync(async services =>
        {
            var staff = services.GetRequiredService<IStaffMemberManager>();
            var member = await staff.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            member.DisplayName = name;
            member.TimeZoneId = "America/New_York";
            member.ContractedHoursPerWeek = 40;
            member.Status = StaffStatus.Active;
            await staff.CreateAsync(member, TestContext.Current.CancellationToken);

            return member.ItemId;
        });

    private static async Task SignInAsync(IPage page, string userName, string password)
    {
        await page.GotoAsync("Login");
        await page.Locator("input[name='LoginForm.UserName']").FillAsync(userName);
        await page.Locator("input[name='LoginForm.Password']").FillAsync(password);
        await page.Locator("form:has(input[name='LoginForm.UserName']) button[type='submit']").First.ClickAsync();
        await page.WaitForURLAsync(url => !url.Contains("/Login", StringComparison.OrdinalIgnoreCase));
    }
}
