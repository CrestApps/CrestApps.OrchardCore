using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Theming;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Users.Core.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using MimeKit;
using OrchardCore.Environment.Shell;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.PlaywrightTests.Users;

/// <summary>
/// A person whose password and other sign-ins are paused, because someone signed in to the account with an e-mailed code,
/// can't get back in by themselves without the mailbox. An administrator opens the user, reads why, and resumes them. The
/// owner, told at sign-in, resets the password by e-mail where the site lets them.
/// </summary>
public sealed partial class HeldSignInsJourneyTests
{
    private const string OwnerName = "pat";

    private const string HeldPassword = "Held-Passw0rd!";

    private const string NewPassword = "Chosen-Passw0rd!";

    // Orchard Core's login form orders its fields with tabindex.
    private static readonly string[] _loginForm = ["tabindex: input#LoginForm_", "tabindex: button.btn.btn-primary \"Log in\""];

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

    /// <summary>
    /// The notice said a reset link had been e-mailed, and nothing had sent one (#1788). It links to the page that sends one
    /// now, and that page gets the owner back in.
    /// </summary>
    /// <param name="viewportName">The viewport.</param>
    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Owner_ResetsThePasswordFromTheNotice_AndSignsInAgain(string viewportName)
    {
        // Arrange
        var tenant = await CreateSiteAsync(allowResetPassword: true);
        var userId = await AddHeldOwnerAsync(tenant);

        await using var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Named(viewportName));

        // Act
        var notice = await SignInWhileHeldAsync(page);

        // Assert: nothing was sent, so nothing says it was.
        await Assertions.Expect(notice).ToContainTextAsync("If that's you, reset your password by email, or contact an administrator.");
        Assert.Empty(Mails(tenant));
        PageAssert.NoFindings("Login", page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync(), _loginForm);
        await page.ScreenshotAsync("held-sign-in-reset-allowed");

        // Act: the link opens the page that mails one, and its link sets a new password.
        await notice.GetByRole(AriaRole.Link, new() { Name = "reset your password by email" }).ClickAsync();
        await Assertions.Expect(page.Page).ToHaveURLAsync(new Uri(tenant.BaseAddress, "ForgotPassword").ToString());
        await page.Page.Locator("input[name$='.UsernameOrEmail']").FillAsync(OwnerName);
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Submit" }).ClickAsync();
        await Assertions.Expect(page.Page).ToHaveURLAsync(new Uri(tenant.BaseAddress, "ForgotPasswordConfirmation").ToString());

        await page.GotoAsync(ResetLink(Assert.Single(Mails(tenant))));
        await page.Page.Locator("input[name$='.UsernameOrEmail']").FillAsync(OwnerName);
        await page.Page.Locator("input[name$='.NewPassword']").FillAsync(NewPassword);
        await page.Page.Locator("input[name$='.PasswordConfirmation']").FillAsync(NewPassword);
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Reset password" }).ClickAsync();
        await Assertions.Expect(page.Page.GetByText("Your password has been reset.")).ToBeVisibleAsync();
        Assert.Empty(page.Problems);

        // Assert
        Assert.False(await IsHeldAsync(userId, tenant.Name));
        await page.SignInAsync(OwnerName, NewPassword);
    }

    /// <summary>
    /// The site turned password reset off, so its page isn't there: the notice names only an administrator (#1788).
    /// </summary>
    /// <param name="viewportName">The viewport.</param>
    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Owner_IsSentToAnAdministrator_WhereNobodyMayResetAPassword(string viewportName)
    {
        // Arrange
        var tenant = await CreateSiteAsync(allowResetPassword: false);
        await AddHeldOwnerAsync(tenant);

        await using var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Named(viewportName));

        // Act
        var notice = await SignInWhileHeldAsync(page);

        // Assert
        await Assertions.Expect(notice).ToContainTextAsync("If that's you, contact an administrator.");
        await Assertions.Expect(notice).Not.ToContainTextAsync("reset", new() { IgnoreCase = true });
        await Assertions.Expect(notice.GetByRole(AriaRole.Link)).ToHaveCountAsync(0);
        Assert.Empty(Mails(tenant));
        PageAssert.NoFindings("Login", page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync(), _loginForm);
        await page.ScreenshotAsync("held-sign-in-reset-off");
    }

    // A site of its own, in the CrestApps theme, whose mail is kept in a folder.
    private async Task<TestTenant> CreateSiteAsync(bool allowResetPassword)
    {
        if (_site.SkipReason is not null || _site.Host is null)
        {
            Assert.Skip(_site.SkipReason ?? "The journey sets up a tenant of its own on the hosted site.");
        }

        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, UsersConstants.Feature.EmailCodeSignIn, OrchardCoreFeatureIds.UsersResetPassword, OrchardCoreFeatureIds.EmailSmtp, ThemingConstants.CrestAppsThemeId);

        await _site.Host.RunRecipeAsync(tenant.Name, new JsonObject
        {
            ["name"] = "HeldSignIns",
            ["steps"] = new JsonArray(
                new JsonObject { ["name"] = "Themes", ["Site"] = ThemingConstants.CrestAppsThemeId },
                new JsonObject
                {
                    ["name"] = "Settings",
                    ["LoginSettings"] = new JsonObject { ["UseSiteTheme"] = true },
                    ["ResetPasswordSettings"] = new JsonObject { ["AllowResetPassword"] = allowResetPassword, ["UseSiteTheme"] = true },
                    ["SmtpSettings"] = new JsonObject
                    {
                        ["IsEnabled"] = true,
                        ["DefaultSender"] = "site@example.com",
                        ["DeliveryMethod"] = "SpecifiedPickupDirectory",
                        ["PickupDirectoryLocation"] = "outbox",
                    },
                }),
        });

        return tenant;
    }

    // The account opens the admin panel, so a code can't sign in to it, and only a reset or an administrator helps.
    private Task<string> AddHeldOwnerAsync(TestTenant tenant)
        => AddHeldUserAsync(OwnerName, tenant.Name, "Editor");

    private static async Task<ILocator> SignInWhileHeldAsync(SitePage page)
    {
        await page.GotoAsync("Login");
        await page.Page.Locator("input[name='LoginForm.UserName']").FillAsync(OwnerName);
        await page.Page.Locator("input[name='LoginForm.Password']").FillAsync(HeldPassword);
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Log in", Exact = true }).ClickAsync();

        // Shown once its transition ended, so the page is checked as a visitor reads it.
        var notice = page.Page.Locator(".toast.show:not(.showing)").Filter(new() { HasText = "sign-ins are paused" });
        await Assertions.Expect(notice).ToBeVisibleAsync();
        await Assertions.Expect(notice).ToHaveCSSAsync("opacity", "1");

        return notice;
    }

    private string[] Mails(TestTenant tenant)
    {
        var folder = Path.Combine(_site.Host.ContentRootPath, "Sites", tenant.Name, "Emails", "outbox");

        return Directory.Exists(folder) ? Directory.GetFiles(folder) : [];
    }

    private static string ResetLink(string mailPath)
    {
        using var message = MimeMessage.Load(mailPath, TestContext.Current.CancellationToken);

        return WebUtility.HtmlDecode(ResetAddress().Match(message.HtmlBody).Value);
    }

    [GeneratedRegex("https?://[^\"'<\\s]+/ResetPassword\\?[^\"'<\\s]+")]
    private static partial Regex ResetAddress();

    private async Task<string> AddHeldUserAsync(string userName)
    {
        if (_site.Host is null)
        {
            Assert.Skip("The test adds its user on the hosted site.");
        }

        // The feature that shows the notice is only ever enabled as a dependency of this one.
        await _site.Host.EnableFeaturesAsync(ShellSettings.DefaultShellName, UsersConstants.Feature.EmailCodeSignIn);

        return await AddHeldUserAsync(userName, ShellSettings.DefaultShellName);
    }

    private Task<string> AddHeldUserAsync(string userName, string tenantName, params string[] roleNames)
        => _site.Host.InTenantAsync(tenantName, async services =>
        {
            var user = new User { UserName = userName, Email = $"{userName}@example.com", EmailConfirmed = true, IsEnabled = true, RoleNames = [.. roleNames] };

            UserCredentialsProof.HoldUnprovedCredentials(user, DateTime.UtcNow);

            var result = await services.GetRequiredService<UserManager<IUser>>().CreateAsync(user, HeldPassword);

            Assert.True(result.Succeeded, string.Join(' ', result.Errors.Select(error => error.Description)));

            return user.UserId;
        });

    private Task<bool> IsHeldAsync(string userId, string tenantName = ShellSettings.DefaultShellName)
        => _site.Host.InTenantAsync(tenantName, async services =>
            UserCredentialsProof.AreUnprovedCredentialsHeld((User)await services.GetRequiredService<UserManager<IUser>>().FindByIdAsync(userId)));
}
