using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.Compliance.Redaction;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Users;

/// <summary>
/// An administrator of a site with Telephony picks the user properties Orchard Core's Users Audit Trail stores, creates a
/// user, and finds the property in the user's event. The page answered 500 and the event was lost, because Telephony added
/// its log redaction to the redactors Users Audit Trail offers.
/// </summary>
public sealed class UserAuditTrailJourneyTests
{
    private const string SettingsPage = "Admin/Users/AuditTrail/Index";

    // Both screens are Orchard Core's own views. The settings page has a sixth-level heading under its title, and the table
    // of an event's user, with its id and the stored properties, is wider than a phone.
    private static readonly string[] _settingsPageUpstream = ["heading-order: h6 \"User properties to store\""];
    private static readonly string[] _eventPageUpstream = ["horizontal-overflow: page is "];

    private readonly SiteFixture _site;

    public UserAuditTrailJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Administrator_StoresAUserPropertyInTheEventsOfUsers(string viewportName)
    {
        // Arrange
        await using var page = await OpenTenantAsync(viewportName);

        // Act: store the e-mail address as it is. Each way to store a property is offered once.
        var response = await page.GotoAsync(SettingsPage);
        Assert.True(response?.Ok, $"{SettingsPage} answered {response?.Status}.");

        var email = page.Page.GetByLabel("Email", new() { Exact = true });
        var offered = await email.Locator("option").EvaluateAllAsync<string[]>("options => options.map(option => option.value)");
        Assert.Equal([nameof(ErasingRedactor), nameof(NullRedactor), "PartialAsteriskRedactor", "RemoveRedactor"], offered.Order(StringComparer.Ordinal));

        await email.SelectOptionAsync(nameof(NullRedactor));
        await page.Page.Locator($"form[action$='/{SettingsPage}'] [type=submit]").ClickAsync();
        await Assertions.Expect(page.Page.GetByLabel("Email", new() { Exact = true })).ToHaveValueAsync(nameof(NullRedactor));
        await AssertPageAsync("user-audit-trail-settings", page, _settingsPageUpstream);

        await page.GotoAsync("Admin/Users/Create");
        await page.Page.Locator("[name='User.UserName']").FillAsync("casey");
        await page.Page.Locator("[name='User.Email']").FillAsync("casey@example.com");
        await page.Page.Locator("[name='User.Password']").FillAsync(TestSiteLogin.Password);
        await page.Page.Locator("[name='User.PasswordConfirmation']").FillAsync(TestSiteLogin.Password);
        await page.Page.Locator("button.save").ClickAsync();
        await Assertions.Expect(page.Page.GetByText("User created successfully.")).ToBeVisibleAsync();

        // Assert: the user's event is there, with the property.
        await page.GotoAsync("Admin/AuditTrail?q=event:Created");
        await page.Page.GetByRole(AriaRole.Link, new() { Name = "Details" }).First.ClickAsync();
        await Assertions.Expect(page.Page.Locator("body")).ToContainTextAsync("\"Email\": \"casey@example.com\"");
        await AssertPageAsync("user-audit-trail-event", page, _eventPageUpstream);
    }

    private static async Task AssertPageAsync(string name, SitePage page, string[] upstreamFindings)
    {
        await page.ScreenshotAsync(name);

        PageAssert.NoFindings(name, page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync(), upstreamFindings);
    }

    private async Task<SitePage> OpenTenantAsync(string viewportName)
    {
        if (_site.SkipReason is not null)
        {
            Assert.Skip(_site.SkipReason);
        }

        if (_site.Host is null)
        {
            Assert.Skip("The test sets up a tenant on the hosted site.");
        }

        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, OrchardCoreFeatureIds.UsersAuditTrail, TelephonyConstants.Feature.Area);
        var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Named(viewportName));

        await page.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);

        return page;
    }
}
