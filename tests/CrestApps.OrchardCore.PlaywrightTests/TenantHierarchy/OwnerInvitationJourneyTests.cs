using System.Text.RegularExpressions;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.TenantHierarchy;

/// <summary>
/// A parent gives a site a plan and invites the person who runs it. They choose a password from the e-mail and land in the admin
/// of their site.
/// </summary>
public sealed partial class OwnerInvitationJourneyTests : IClassFixture<ParentSiteFixture>
{
    private const string NewPassword = "Chosen-by-me-1!";

    private readonly ParentSiteFixture _parent;

    /// <summary>
    /// Initializes a new instance of the <see cref="OwnerInvitationJourneyTests"/> class.
    /// </summary>
    /// <param name="parent">The parent tenant.</param>
    public OwnerInvitationJourneyTests(ParentSiteFixture parent)
    {
        _parent = parent;
    }

    /// <summary>
    /// Gets the viewports to run at.
    /// </summary>
    public static TheoryData<string> Viewports
        => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AnInvitedAdministrator_ChoosesAPassword_AndRunsTheSite(string viewportName)
    {
        // Arrange
        await using var page = await _parent.OpenAsync(viewportName);
        var key = Guid.NewGuid().ToString("N")[..8];
        var email = $"pat{key}@example.com";
        var site = await _parent.AddSiteAsync($"Harbor Training {key}", $"harbor{key}");
        await _parent.UseThemeAsync(site);
        var list = new AdminListPage(page);

        // Act and assert: nobody is invited yet.
        await page.GotoAsync("Admin/children");
        await list.Row(site.DisplayName).Locator("[data-bs-toggle='dropdown']:visible").First.ClickAsync();
        await page.Page.GetByRole(AriaRole.Link, new() { Name = "Site administrator" }).ClickAsync();
        await page.Page.WaitForURLAsync("**/administrator");
        await CheckAsync(page, "site-administrator-invite");
        await page.Page.Locator("#Name").FillAsync("Pat");
        await page.Page.Locator("#Email").FillAsync("wrong" + email);
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Send invitation" }).ClickAsync();
        await Assertions.Expect(page.Page.GetByText("hasn't chosen a password yet")).ToBeVisibleAsync();

        // A typing mistake is put right by sending it again to the right address.
        await page.Page.Locator("#Email").FillAsync(email);
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Send again" }).ClickAsync();
        await Assertions.Expect(page.Page.Locator(".alert-info")).ToContainTextAsync(email);
        await CheckAsync(page, "site-administrator-invited");

        await using (var wrong = await _parent.OpenChildAsync(FindLink("wrong" + email), viewportName))
        {
            await Assertions.Expect(wrong.Page.GetByRole(AriaRole.Heading, new() { Name = "This link no longer works" })).ToBeVisibleAsync();
            await wrong.ScreenshotAsync("site-administrator-old-link");
        }

        await using (var person = await _parent.OpenChildAsync(FindLink(email), viewportName))
        {
            await Assertions.Expect(person.Page.GetByRole(AriaRole.Heading, new() { Name = "Welcome to " + site.DisplayName })).ToBeVisibleAsync();
            await CheckAsync(person, "site-administrator-password");
            await person.Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Dark });
            await CheckAsync(person, "site-administrator-password-dark");
            await person.Page.Locator("#Password").FillAsync(NewPassword);
            await person.Page.Locator("#PasswordConfirmation").FillAsync(NewPassword + "x");
            await person.Page.GetByRole(AriaRole.Button, new() { Name = "Save and continue" }).ClickAsync();
            await Assertions.Expect(person.Page.GetByText("The two passwords are not the same.")).ToBeVisibleAsync();
            await person.Page.Locator("#Password").FillAsync(NewPassword);
            await person.Page.Locator("#PasswordConfirmation").FillAsync(NewPassword);
            await person.Page.GetByRole(AriaRole.Button, new() { Name = "Save and continue" }).ClickAsync();
            await person.Page.WaitForURLAsync("**/Admin");
            Assert.Empty(person.Problems);
        }

        await page.Page.ReloadAsync();
        await Assertions.Expect(page.Page.Locator(".alert-success")).ToContainTextAsync(email);
        await Assertions.Expect(page.Page.Locator("#Email")).ToHaveCountAsync(0);
        await CheckAsync(page, "site-administrator-accepted");
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ASmallerPlan_MarksWhatItNoLongerIncludes(string viewportName)
    {
        // Arrange
        await using var page = await _parent.OpenAsync(viewportName);
        var key = Guid.NewGuid().ToString("N")[..8];
        var site = await _parent.AddSiteAsync($"Planned {key}", $"planned{key}");
        await _parent.Host.EnableFeaturesAsync(site.TenantName, "OrchardCore.Forms");

        // Act
        await page.GotoAsync($"Admin/children/{site.EntryId}/edit");
        await page.Page.Locator("#PlanName, [name$='PlanName']").First.FillAsync("Starter");
        await page.Page.Locator("select[name$='FeatureProfile']").SelectOptionAsync("starter");
        await CheckAsync(page, "child-plan-edit");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Save" }).First.ClickAsync();
        await page.Page.WaitForURLAsync("**/children");
        await page.GotoAsync($"Admin/children/{site.EntryId}/edit");

        // Assert
        await Assertions.Expect(page.Page.GetByText("On, but not in the plan")).ToBeVisibleAsync();
        await page.Page.GetByRole(AriaRole.Link, new() { Name = "Turn them off on the features page" }).ClickAsync();
        await new AdminListPage(page).SearchAsync("OrchardCore.Forms");
        await Assertions.Expect(page.Page.GetByText("Not in the plan")).ToBeVisibleAsync();
        await page.ScreenshotAsync("child-plan-features");
        Assert.Empty(page.Problems);
    }

    private string FindLink(string email)
        => Link().Match(Assert.Single(_parent.GetEmails(email))).Value;

    private static async Task CheckAsync(SitePage page, string name)
    {
        await page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync());
    }

    [GeneratedRegex(@"https?://\S+/site-administrator/\S+")]
    private static partial Regex Link();
}
