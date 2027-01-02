using CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests.Infrastructure;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests;

/// <summary>
/// Agreement types in the browser: an administrator makes a type with hours in it, starts an agreement from it, gives the
/// agreement coverage and a recurring line, and finds the type and the agreement in their lists.
/// </summary>
public sealed class AgreementWorkflowsTests
{
    private readonly ProfessionalServicesSiteFixture _site;

    public AgreementWorkflowsTests(ProfessionalServicesSiteFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task AgreementFromType_WithCoverageAndARecurringLine_IsListed()
    {
        _site.SkipWhenUnavailable();

        // Arrange
        await using var context = await _site.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = _site.SiteUrl.ToString() });
        var page = await context.NewPageAsync();
        var typeName = "Managed services " + Guid.NewGuid().ToString("n")[..6];
        await SignInAsync(page);

        // Act: the type.
        var create = await page.GotoAsync("Admin/agreements/types/create");
        Assert.True(create?.Ok, $"The type editor answered {create?.Status}: {await page.Locator("body").InnerTextAsync()}");
        await page.Locator("input[name$='.Name']").First.FillAsync(typeName);
        await page.Locator("select[name$='.Kind']").First.SelectOptionAsync("RecurringService");
        await page.Locator("input[name$='.TermMonths']").First.FillAsync("12");
        await page.Locator("input[name$='.Currency']").First.FillAsync("USD");
        await page.Locator("button:has-text('Add entitlement')").First.ClickAsync();
        await page.Locator("fieldset[data-repeater-row]:has-text('New entitlement') select[name$='.Kind']").First.SelectOptionAsync("Hours");
        await page.Locator("fieldset[data-repeater-row]:has-text('New entitlement') input[name$='.Amount']").First.FillAsync("10");
        await page.Locator(".action-bar-bottom button[type='submit']").First.ClickAsync();
        await page.WaitForURLAsync(url => url.Contains("/agreements/types", StringComparison.OrdinalIgnoreCase) && !url.Contains("/create", StringComparison.OrdinalIgnoreCase));
        var typesList = await page.Locator("body").InnerTextAsync();

        // The agreement from the type.
        await page.Locator("li, tr, .list-group-item", new PageLocatorOptions { HasTextString = typeName }).First.Locator("a:has-text('Add agreement')").ClickAsync();
        await page.WaitForURLAsync(url => url.Contains("typeId=", StringComparison.OrdinalIgnoreCase));
        var form = await page.Locator("form").Last.InnerTextAsync();
        await page.Locator("button:has-text('Add rule')").First.ClickAsync();
        await page.Locator("fieldset[data-repeater-row]:has-text('New rule') input[name$='.AddCatchAll']").First.CheckAsync();
        await page.Locator("button:has-text('Add recurring line')").First.ClickAsync();
        await page.Locator("fieldset[data-repeater-row]:has-text('New recurring line') input[name$='.Description']").First.FillAsync("Workstations");
        await page.Locator(".action-bar-bottom button[type='submit']").First.ClickAsync();
        await page.WaitForURLAsync(url => !url.Contains("/create", StringComparison.OrdinalIgnoreCase));
        await page.GotoAsync("Admin/agreements");
        var afterSave = await page.Locator("body").InnerTextAsync();

        // Assert
        Assert.Contains(typeName, typesList, StringComparison.Ordinal);
        Assert.Contains("Entitlements", form, StringComparison.Ordinal);
        Assert.Contains("Coverage", form, StringComparison.Ordinal);
        Assert.Contains("Lifecycle", form, StringComparison.Ordinal);
        Assert.Contains(typeName, afterSave, StringComparison.Ordinal);
    }

    private async Task SignInAsync(IPage page)
    {
        await page.GotoAsync("Login");
        await page.Locator("input[name='LoginForm.UserName']").FillAsync(_site.UserName);
        await page.Locator("input[name='LoginForm.Password']").FillAsync(_site.Password);
        await page.Locator("form:has(input[name='LoginForm.UserName']) button[type='submit']").First.ClickAsync();
        await page.WaitForURLAsync(url => !url.Contains("/Login", StringComparison.OrdinalIgnoreCase));
    }
}
