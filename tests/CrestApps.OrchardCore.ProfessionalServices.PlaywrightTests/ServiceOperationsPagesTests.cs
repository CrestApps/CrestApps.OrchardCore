using CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests.Infrastructure;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests;

/// <summary>
/// The service operations pages open for an administrator: the lists and editors of ticket templates, recurring tickets and
/// escalation chains, New From Template, and the client portal; and the professional services insight cards page and their settings.
/// </summary>
public sealed class ServiceOperationsPagesTests
{
    private readonly ProfessionalServicesSiteFixture _site;

    public ServiceOperationsPagesTests(ProfessionalServicesSiteFixture site)
    {
        _site = site;
    }

    [Theory]
    [InlineData("Admin/tickets/templates", "Ticket templates")]
    [InlineData("Admin/tickets/templates/create", "Add ticket template")]
    [InlineData("Admin/tickets/recurring", "Recurring tickets")]
    [InlineData("Admin/tickets/recurring/create", "Add recurring ticket")]
    [InlineData("Admin/tickets/escalations", "Escalation chains")]
    [InlineData("Admin/tickets/escalations/create", "Add escalation chain")]
    [InlineData("Admin/tickets/new-from-template", "New from template")]
    [InlineData("Admin/Reports/view/tickets-service-levels", "Ticket service level compliance")]
    [InlineData("Admin/professional-services/insights", "Professional services insights")]
    [InlineData("Admin/Settings/professional-services-analytics", "Insight cards")]
    [InlineData("portal", "Client portal")]
    public async Task Page_OpensForAnAdministrator(string path, string heading)
    {
        _site.SkipWhenUnavailable();

        // Arrange
        await using var context = await _site.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = _site.SiteUrl.ToString() });
        var page = await context.NewPageAsync();
        await page.GotoAsync("Login");
        await page.Locator("input[name='LoginForm.UserName']").FillAsync(_site.UserName);
        await page.Locator("input[name='LoginForm.Password']").FillAsync(_site.Password);
        await page.Locator("form:has(input[name='LoginForm.UserName']) button[type='submit']").First.ClickAsync();
        await page.WaitForURLAsync(url => !url.Contains("/Login", StringComparison.OrdinalIgnoreCase));

        // Act
        var response = await page.GotoAsync(path);
        var text = await page.Locator("body").InnerTextAsync();

        // Assert
        Assert.True(response?.Ok, $"{path} answered {response?.Status}.");
        Assert.Contains(heading, text, StringComparison.Ordinal);
    }
}
