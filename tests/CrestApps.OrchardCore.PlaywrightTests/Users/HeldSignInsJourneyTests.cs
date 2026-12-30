using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Users.Core.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.PlaywrightTests.Users;

/// <summary>
/// A person whose password and other sign-ins are paused, because someone signed in to the account with an e-mailed code,
/// can't get back in by themselves without the mailbox. An administrator opens the user, reads why, and resumes them.
/// </summary>
public sealed class HeldSignInsJourneyTests
{
    private readonly SiteFixture _site;

    public HeldSignInsJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Administrator_ResumesTheSignInsOfAHeldUser(string viewportName)
    {
        // Arrange
        var userId = await AddHeldUserAsync($"held-{viewportName}");

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));
        await page.GotoAsync($"Admin/Users/Edit/{userId}");

        var notice = page.Page.Locator(".alert").Filter(new() { HasText = "Sign-ins paused" });
        await Assertions.Expect(notice).ToBeVisibleAsync();
        await page.ScreenshotAsync("held-sign-ins");

        // The rest of the page is Orchard Core's user editor, so only what the notice adds is checked.
        Assert.Empty(page.Problems);
        Assert.DoesNotContain(await page.CheckUxAsync(), finding => finding.Contains("ResumeHeldSignIns", StringComparison.OrdinalIgnoreCase) || finding.Contains("resume-sign-ins", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(await page.CheckAccessibilityAsync(), finding => finding.Contains("alert-warning", StringComparison.OrdinalIgnoreCase) || finding.Contains("resume-sign-ins", StringComparison.OrdinalIgnoreCase));

        // Act: the first click only asks.
        await notice.GetByText("Resume sign-ins").ClickAsync();
        await Assertions.Expect(page.Page.Locator(".modal.show .modal-body")).ToContainTextAsync("Resume them?");
        await page.ScreenshotAsync("held-sign-ins-confirm");
        Assert.True(await IsHeldAsync(userId));

        await page.Page.Locator(".modal.show #modalOkButton").ClickAsync();

        // Assert
        await Assertions.Expect(page.Page.GetByText("This user can sign in again.")).ToBeVisibleAsync();
        await Assertions.Expect(notice).ToHaveCountAsync(0);
        await page.ScreenshotAsync("held-sign-ins-resumed");
        Assert.False(await IsHeldAsync(userId));
        Assert.Empty(page.Problems);
    }

    private async Task<string> AddHeldUserAsync(string userName)
    {
        if (_site.Host is null)
        {
            Assert.Skip("The test adds its user on the hosted site.");
        }

        // The feature that shows the notice is only ever enabled as a dependency of this one.
        await _site.Host.EnableFeaturesAsync(ShellSettings.DefaultShellName, UsersConstants.Feature.EmailCodeSignIn);

        return await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var user = new User { UserName = userName, Email = $"{userName}@example.com", EmailConfirmed = true, IsEnabled = true };

            UserCredentialsProof.HoldUnprovedCredentials(user, DateTime.UtcNow);

            var result = await services.GetRequiredService<UserManager<IUser>>().CreateAsync(user, "Held-Passw0rd!");

            Assert.True(result.Succeeded, string.Join(' ', result.Errors.Select(error => error.Description)));

            return user.UserId;
        });
    }

    private Task<bool> IsHeldAsync(string userId)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
            UserCredentialsProof.AreUnprovedCredentialsHeld((User)await services.GetRequiredService<UserManager<IUser>>().FindByIdAsync(userId)));
}
