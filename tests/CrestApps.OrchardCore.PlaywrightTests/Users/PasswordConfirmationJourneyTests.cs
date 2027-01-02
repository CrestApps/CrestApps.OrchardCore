using System.Security.Claims;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.PlaywrightTests.Users;

/// <summary>
/// An application that is connected to a person's account asks for pay, and the person opens the link it gives: they see who
/// asks, mistype their password once, confirm it and are sent back to the application. A link that is over says so.
/// </summary>
public sealed class PasswordConfirmationJourneyTests
{
    private const string PageAddress = "Admin/confirm-password?connection=";

    private readonly SiteFixture _site;

    public PasswordConfirmationJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Person_ConfirmsTheirPassword_ForAnApplicationThatAsksForTheirPay(string viewportName)
    {
        if (_site.SkipReason is not null)
        {
            Assert.Skip(_site.SkipReason);
        }

        if (_site.Host is null)
        {
            Assert.Skip("The test asks for a link on the hosted site.");
        }

        // Arrange
        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, UsersConstants.Feature.DisplayName);

        await using var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Named(viewportName));

        await page.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);

        var link = await AskAsApplicationAsync(tenant, (confirmation, user) => confirmation.GetConfirmationUrlAsync(user));

        // Act and assert: the page says who asks, and a wrong password is told at the box.
        Assert.False(await IsConfirmedAsync(tenant));
        await page.GotoAsync(link);
        await Assertions.Expect(page.Page.GetByText("The application payroll-helper, which is connected to your account")).ToBeVisibleAsync();
        await AssertPageAsync("confirm-password", page);

        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Confirm", Exact = true }).ClickAsync();
        await Assertions.Expect(page.Page.GetByText("Enter your password.", new() { Exact = true })).ToBeVisibleAsync();

        await page.Page.GetByLabel("Your password").FillAsync("Not-the-password1!");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Confirm", Exact = true }).ClickAsync();
        await Assertions.Expect(page.Page.GetByText("That isn't your password.")).ToBeVisibleAsync();
        await AssertPageAsync("confirm-password-wrong", page);
        Assert.False(await IsConfirmedAsync(tenant));

        // The right one confirms the application that asked.
        await page.Page.GetByLabel("Your password").FillAsync(TestSiteLogin.Password);
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Confirm", Exact = true }).ClickAsync();
        await Assertions.Expect(page.Page.GetByText("Go back to the chat or the application")).ToBeVisibleAsync();
        await AssertPageAsync("confirm-password-done", page);
        Assert.True(await IsConfirmedAsync(tenant));

        // A link that is over has no password box.
        await page.GotoAsync(PageAddress + "over");
        await Assertions.Expect(page.Page.GetByText("This link has expired")).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.GetByLabel("Your password")).ToHaveCountAsync(0);
        await AssertPageAsync("confirm-password-expired", page);
    }

    private static async Task AssertPageAsync(string name, SitePage page)
    {
        await page.ScreenshotAsync(name);

        PageAssert.NoFindings(name, page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync());
    }

    private Task<bool> IsConfirmedAsync(TestTenant tenant)
        => AskAsApplicationAsync(tenant, (confirmation, user) => confirmation.IsConfirmedAsync(user));

    // What a request with the token of a connected application sees.
    private Task<T> AskAsApplicationAsync<T>(TestTenant tenant, Func<IConnectionPasswordConfirmation, ClaimsPrincipal, Task<T>> ask)
        => _site.Host.InTenantAsync(tenant.Name, async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();
            var user = await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(await users.FindByNameAsync(TestSiteLogin.UserName));

            user.AddIdentity(new ClaimsIdentity([new Claim("client_id", "payroll-helper")]));

            var request = services.GetRequiredService<IHttpContextAccessor>().HttpContext.Request;

            request.Scheme = tenant.BaseAddress.Scheme;
            request.Host = new HostString(tenant.BaseAddress.Authority);
            request.PathBase = tenant.BaseAddress.AbsolutePath.TrimEnd('/');
            request.Headers.Authorization = "Bearer payroll-helper";

            return await ask(services.GetRequiredService<IConnectionPasswordConfirmation>(), user);
        });
}
