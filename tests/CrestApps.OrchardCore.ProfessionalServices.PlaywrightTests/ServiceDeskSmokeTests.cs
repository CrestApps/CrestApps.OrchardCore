using CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests.Infrastructure;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests;

/// <summary>
/// The smallest end-to-end path of a professional services site: an administrator signs in and opens the Service Desk.
/// </summary>
public sealed class ServiceDeskSmokeTests
{
    private readonly ProfessionalServicesSiteFixture _site;

    public ServiceDeskSmokeTests(ProfessionalServicesSiteFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task SignIn_ThenOpenServiceDesk()
    {
        _site.SkipWhenUnavailable();

        // Arrange
        await using var context = await _site.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = _site.SiteUrl.ToString() });
        var page = await context.NewPageAsync();

        // Act
        await page.GotoAsync("Login");
        await page.Locator("input[name='LoginForm.UserName']").FillAsync(_site.UserName);
        await page.Locator("input[name='LoginForm.Password']").FillAsync(_site.Password);
        await page.Locator("form:has(input[name='LoginForm.UserName']) button[type='submit']").First.ClickAsync();
        await page.WaitForURLAsync(url => !url.Contains("/Login", StringComparison.OrdinalIgnoreCase));

        var admin = await page.GotoAsync("Admin");
        var menu = await page.Locator("body").InnerTextAsync();
        var tickets = await page.GotoAsync("Admin/tickets");

        // Assert
        Assert.True(admin?.Ok, $"The dashboard answered {admin?.Status}.");
        Assert.Contains("Service desk", menu, StringComparison.Ordinal);
        Assert.True(tickets?.Ok, $"The ticket list answered {tickets?.Status}.");
        Assert.EndsWith("/Admin/tickets", new Uri(page.Url).AbsolutePath, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Tickets", await page.Locator("body").InnerTextAsync(), StringComparison.Ordinal);
    }
}
