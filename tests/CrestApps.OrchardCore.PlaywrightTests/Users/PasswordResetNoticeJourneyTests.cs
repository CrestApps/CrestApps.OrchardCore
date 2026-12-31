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
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.PlaywrightTests.Users;

/// <summary>
/// The owner of an account whose sign-ins are paused sets a new password from the e-mailed link. That removes the external
/// logins and passkeys nobody proved are theirs, and the page after it says which. An owner who confirms the address with a
/// code instead loses the password, and is sent to the reset only while the site offers it (#1800).
/// </summary>
public sealed partial class PasswordResetNoticeJourneyTests
{
    private const string OwnerName = "kate";
    private const string FirstPassword = "First-Passw0rd!";
    private const string NewPassword = "Chosen-Passw0rd!";

    private readonly SiteFixture _site;

    public PasswordResetNoticeJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Owner_IsToldWhichSignInsTheResetRemoved(string viewportName)
    {
        // Arrange
        var tenant = await CreateSiteAsync();
        await AddHeldOwnerAsync(tenant);
        await using var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Named(viewportName));

        // Act
        await page.GotoAsync("ForgotPassword");
        await page.Page.Locator("input[name$='.UsernameOrEmail']").FillAsync(OwnerName);
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Submit" }).ClickAsync();
        await Assertions.Expect(page.Page).ToHaveURLAsync(new Uri(tenant.BaseAddress, "ForgotPasswordConfirmation").ToString());
        await page.GotoAsync(ResetLink(tenant));
        await page.Page.Locator("input[name$='.UsernameOrEmail']").FillAsync(OwnerName);
        await page.Page.Locator("input[name$='.NewPassword']").FillAsync(NewPassword);
        await page.Page.Locator("input[name$='.PasswordConfirmation']").FillAsync(NewPassword);
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Reset password" }).ClickAsync();

        // Assert
        await Assertions.Expect(page.Page.GetByText("Your password has been reset.")).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.GetByText("Resetting the password removed this account's external logins (GitHub), because they may not have been yours.")).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.GetByText("This account's passkeys were removed too.")).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.Locator(".toast.show:not(.showing)")).ToHaveCountAsync(2);
        await page.ScreenshotAsync("password-reset-notice");
        PageAssert.NoFindings("ResetPasswordConfirmation", page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync());

        await _site.Host.InTenantAsync(tenant.Name, async services =>
        {
            var owner = (User)await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(OwnerName);

            Assert.False(UserCredentialsProof.AreUnprovedCredentialsHeld(owner));
            Assert.Empty(owner.LoginInfos);
            Assert.Empty(owner.Passkeys);
        });
        await page.SignInAsync(OwnerName, NewPassword);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Owner_WhoConfirmsTheAddress_IsSentToTheReset_OnlyWhileTheSiteOffersIt(string viewportName)
    {
        // Arrange: Pat never confirmed the address, which the site asks for. Kate did, before anyone proved the password.
        var tenant = await CreateSiteAsync();
        await _site.Host.RunRecipeAsync(tenant.Name, Settings("RegistrationSettings", new JsonObject { ["UsersMustValidateEmail"] = true }));
        await _site.Host.EnableFeaturesAsync(tenant.Name, OrchardCoreFeatureIds.UsersRegistration);
        await AddOwnerAsync(tenant, "pat", emailConfirmed: false);
        await AddOwnerAsync(tenant, OwnerName, emailConfirmed: true);

        // Act and assert: signing in with a code, on a site that lets users reset their password.
        await using (var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Named(viewportName)))
        {
            await page.GotoAsync("sign-in/email?returnUrl=" + Uri.EscapeDataString(tenant.BaseAddress.AbsolutePath + "ChangePassword"));
            await page.Page.GetByLabel("Email").FillAsync("pat@example.com");
            await page.Page.GetByRole(AriaRole.Button, new() { Name = "Email me a code" }).ClickAsync();
            await page.Page.GetByLabel("Code").FillAsync(await MailedCodeAsync(tenant, "pat"));
            await page.Page.GetByRole(AriaRole.Button, new() { Name = "Sign in", Exact = true }).ClickAsync();
            await AssertNoticeAsync(page, "Sign in with a code next time, or set a new password with \"Forgot your password?\".", "confirmed-reset-offered");
        }

        // Act and assert: confirming the address, once users may not reset their password any more.
        await _site.Host.RunRecipeAsync(tenant.Name, Settings("ResetPasswordSettings", new JsonObject { ["AllowResetPassword"] = false }));

        await using (var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Named(viewportName)))
        {
            await page.SignInAsync(OwnerName, FirstPassword);
            await page.GotoAsync("sign-in/email/confirm?returnUrl=" + Uri.EscapeDataString(tenant.BaseAddress.AbsolutePath + "ChangePassword"));
            await page.Page.GetByRole(AriaRole.Button, new() { Name = "Email me a code" }).ClickAsync();
            await page.Page.GetByLabel("Code").FillAsync(await MailedCodeAsync(tenant, OwnerName));
            await page.Page.GetByRole(AriaRole.Button, new() { Name = "Confirm" }).ClickAsync();
            await AssertNoticeAsync(page, "were removed: sign in with a code, or contact an administrator.", "confirmed-no-reset");
        }
    }

    // Orchard Core's page the notice shows on isn't checked, only what the notice adds.
    private static async Task AssertNoticeAsync(SitePage page, string text, string screenshot)
    {
        await Assertions.Expect(page.Page.Locator(".toast.show:not(.showing)").Filter(new() { HasText = text })).ToBeVisibleAsync();
        await page.ScreenshotAsync(screenshot);
        Assert.Empty(page.Problems);
    }

    private static JsonObject Settings(string name, JsonObject values)
        => new()
        {
            ["name"] = "Settings",
            ["steps"] = new JsonArray(new JsonObject { ["name"] = "Settings", [name] = values }),
        };

    // A site of its own, in the CrestApps theme, whose mail is kept in a folder.
    private async Task<TestTenant> CreateSiteAsync()
    {
        if (_site.SkipReason is not null || _site.Host is null)
        {
            Assert.Skip(_site.SkipReason ?? "The journey sets up a tenant of its own on the hosted site.");
        }

        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, UsersConstants.Feature.EmailCodeSignIn, OrchardCoreFeatureIds.UsersResetPassword, OrchardCoreFeatureIds.EmailSmtp, ThemingConstants.CrestAppsThemeId);

        await _site.Host.RunRecipeAsync(tenant.Name, new JsonObject
        {
            ["name"] = "PasswordResetNotice",
            ["steps"] = new JsonArray(
                new JsonObject { ["name"] = "Themes", ["Site"] = ThemingConstants.CrestAppsThemeId },
                new JsonObject
                {
                    ["name"] = "Settings",
                    ["LoginSettings"] = new JsonObject { ["UseSiteTheme"] = true },
                    ["ResetPasswordSettings"] = new JsonObject { ["AllowResetPassword"] = true, ["UseSiteTheme"] = true },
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

    // What an e-mailed code sign-in leaves of an account somebody registered with the owner's address: its password, its
    // GitHub login and its passkey are paused.
    private Task AddHeldOwnerAsync(TestTenant tenant)
        => _site.Host.InTenantAsync(tenant.Name, async services =>
        {
            var manager = services.GetRequiredService<UserManager<IUser>>();
            var user = new User { UserName = OwnerName, Email = OwnerName + "@example.com", EmailConfirmed = true, IsEnabled = true };

            user.LoginInfos.Add(new UserLoginInfo("GitHub", "github-1", "GitHub"));
            UserCredentialsProof.HoldUnprovedCredentials(user, DateTime.UtcNow);
            AssertSucceeded(await manager.CreateAsync(user, FirstPassword));
            AssertSucceeded(await manager.AddOrUpdatePasskeyAsync(user, new UserPasskeyInfo([1, 2, 3], [4, 5, 6], DateTimeOffset.UtcNow, 0, ["internal"], isUserVerified: true, isBackupEligible: false, isBackedUp: false, [7], [8]) { Name = "Laptop" }));
        });

    // An account with a password that nobody proved is the owner's.
    private Task AddOwnerAsync(TestTenant tenant, string userName, bool emailConfirmed)
        => _site.Host.InTenantAsync(tenant.Name, async services => AssertSucceeded(await services.GetRequiredService<UserManager<IUser>>().CreateAsync(
            new User { UserName = userName, Email = userName + "@example.com", EmailConfirmed = emailConfirmed, IsEnabled = true },
            FirstPassword)));

    private static void AssertSucceeded(IdentityResult result)
        => Assert.True(result.Succeeded, string.Join(' ', result.Errors.Select(error => error.Description)));

    private string Outbox(TestTenant tenant)
        => Path.Combine(_site.Host.ContentRootPath, "Sites", tenant.Name, "Emails", "outbox");

    // The code is mailed after the page is shown.
    private async Task<string> MailedCodeAsync(TestTenant tenant, string userName)
    {
        string code = null;

        Assert.True(await Task.Run(() => SpinWait.SpinUntil(() => (code = FindCode(Outbox(tenant), userName)) is not null, TimeSpan.FromSeconds(30))), "No code was mailed.");

        return code;
    }

    private static string FindCode(string outbox, string userName)
    {
        foreach (var file in Directory.Exists(outbox) ? Directory.GetFiles(outbox) : [])
        {
            try
            {
                using var message = MimeMessage.Load(file);

                if (message.To.Mailboxes.Any(mailbox => mailbox.Address == userName + "@example.com") && Code().Match(message.TextBody ?? string.Empty) is { Success: true } match)
                {
                    return match.Value;
                }
            }
            catch (Exception exception) when (exception is IOException or FormatException)
            {
                // The message is still being written.
            }
        }

        return null;
    }

    private string ResetLink(TestTenant tenant)
    {
        using var message = MimeMessage.Load(Assert.Single(Directory.GetFiles(Outbox(tenant))), TestContext.Current.CancellationToken);

        return WebUtility.HtmlDecode(ResetAddress().Match(message.HtmlBody).Value);
    }

    [GeneratedRegex("https?://[^\"'<\\s]+/ResetPassword\\?[^\"'<\\s]+")]
    private static partial Regex ResetAddress();

    [GeneratedRegex("\\b[0-9]{8}\\b")]
    private static partial Regex Code();
}
