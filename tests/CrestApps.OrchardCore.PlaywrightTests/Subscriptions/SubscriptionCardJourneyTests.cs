using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Subscriptions;

/// <summary>
/// A subscriber puts a missing payment right from the link of a message or from their account, and staff see what was sent and
/// set how long a subscriber has.
/// </summary>
public sealed class SubscriptionCardJourneyTests
{
    private readonly SiteFixture _site;

    public SubscriptionCardJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ASubscriber_PaysFromTheLink_WithoutSigningIn(string viewportName)
    {
        // Arrange
        await using var page = await OpenSiteAsync(viewportName, signedIn: false);
        var id = await CreateAsync("Garden club", 25m);
        await FailAsync(id);

        // Act 1
        await page.GotoAsync(await PathAsync(id));

        // Assert 1
        await Expect(page.Page.GetByText("We have not received this payment yet.")).ToBeVisibleAsync();
        await CheckAsync(page, "subscription-card-due");
        await CheckInDarkAsync(page, "subscription-card-due-dark");

        // Act 2
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Enter a card and pay USD 25.00" }).ClickAsync();

        // Assert 2
        await Expect(page.Page.GetByText("Your payment was received")).ToBeVisibleAsync();
        await Expect(page.Page.GetByText("Your next payment is on")).ToBeVisibleAsync();
        await CheckAsync(page, "subscription-card-paid");
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ADeclinedCard_AndALinkThatNoLongerWorks_SayWhatToDo(string viewportName)
    {
        // Arrange: the test provider declines an amount that ends in .02.
        await using var page = await OpenSiteAsync(viewportName, signedIn: false);
        var id = await CreateAsync("Tool library", 25.02m);
        await FailAsync(id);
        await page.GotoAsync(await PathAsync(id));

        // Act and assert
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Enter a card and pay" }).ClickAsync();
        await Expect(page.Page.GetByText("the payment didn't go through")).ToBeVisibleAsync();
        await Expect(page.Page.GetByRole(AriaRole.Button, new() { Name = "Enter a card and pay" })).ToBeVisibleAsync();
        await CheckAsync(page, "subscription-card-declined");

        await page.GotoAsync("subscriptions/card/nonsense");
        await Expect(page.Page.GetByRole(AriaRole.Heading, new() { Name = "This link no longer works" })).ToBeVisibleAsync();
        page.ClearProblems();
        await CheckAsync(page, "subscription-card-invalid");
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ACustomer_FindsThePageFromTheirAccount(string viewportName)
    {
        // Arrange
        await using var page = await OpenSiteAsync(viewportName, signedIn: false);
        var name = "member" + Guid.NewGuid().ToString("N")[..8];
        var ownerId = await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, services => OrchardTestHost.CreateUserAsync(services, name));
        await CreateAsync("Seed library", 10m, subscription => subscription.OwnerId = ownerId);
        await FailAsync(await CreateAsync("Garden club", 25m, subscription => subscription.OwnerId = ownerId));
        await page.SignInAsync(name, TestSiteLogin.Password);

        // Act
        await page.GotoAsync("account/subscriptions");

        // Assert
        await Expect(page.Page.GetByRole(AriaRole.Link, new() { Name = "Change card" })).ToHaveCountAsync(1);
        await Expect(page.Page.GetByText("It keeps working until")).ToBeVisibleAsync();
        await CheckAsync(page, "account-subscriptions-overdue");
        await page.Page.GetByRole(AriaRole.Link, new() { Name = "Pay now" }).ClickAsync();
        await Expect(page.Page.GetByRole(AriaRole.Heading, new() { Name = "Garden club" })).ToBeVisibleAsync();
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Staff_SeeWhatIsSent_AndSetTheGraceDays(string viewportName)
    {
        // Arrange
        await using var page = await OpenSiteAsync(viewportName, signedIn: true);
        var id = await CreateAsync("Garden club", 25m);
        await FailAsync(id);

        // Act and assert: what is planned about the agreement.
        await page.GotoAsync($"Admin/subscription-agreements/Detail/{id}");
        await Expect(page.Page.GetByText("Last warning before an unpaid subscription ends").First).ToBeVisibleAsync();
        await Expect(page.Page.GetByText("Counts back from")).ToHaveCountAsync(1);
        await CheckAsync(page, "subscription-agreement-follow-ups");

        // The grace days.
        await page.GotoAsync("Admin/Settings/subscriptions");
        var days = page.Page.GetByLabel("Grace days");
        await days.FillAsync("120");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).First.ClickAsync();
        Assert.False(await days.EvaluateAsync<bool>("input => input.validity.valid"));
        await days.FillAsync("10");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).First.ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Expect(page.Page.GetByLabel("Grace days")).ToHaveValueAsync("10");
        await CheckAsync(page, "subscription-settings-grace-days");

        // Their schedule.
        await page.GotoAsync("Admin/Settings/followUps");
        await Expect(page.Page.GetByText("Days before the date, separated by commas").First).ToBeVisibleAsync();
        await CheckAsync(page, "follow-up-settings-subscriptions");
    }

    private static ILocatorAssertions Expect(ILocator locator)
        => Assertions.Expect(locator);

    private static async Task CheckInDarkAsync(SitePage page, string name)
    {
        await page.Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Dark });
        await page.Page.ReloadAsync();
        await CheckAsync(page, name);
        await page.Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Light });
        await page.Page.ReloadAsync();
    }

    private static async Task CheckAsync(SitePage page, string name)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(name);

        PageAssert.NoFindings(name, page, accessibility, ux);
    }

    private Task<string> CreateAsync(string title, decimal amount, Action<Subscription> change = null)
        => JourneySubscriptions.CreateAsync(_site.Host, title, SubscriptionStatus.Active, (subscription, now) =>
        {
            subscription.BilledOffline = false;
            subscription.ProviderKey = "test";
            subscription.ProviderSubscriptionId = "test_sub_" + Guid.NewGuid().ToString("N")[..8];
            subscription.Amount = amount;
            subscription.CurrentPeriodStartUtc = now.AddMonths(-1);
            subscription.CurrentPeriodEndUtc = now.AddHours(1);
            subscription.NextBillingUtc = now.AddHours(1);
            change?.Invoke(subscription);
        });

    private Task<Subscription> FailAsync(string id)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, services => services.GetRequiredService<ISubscriptionLifecycleService>()
            .MarkPastDueAsync(id, "The card was declined.", TestContext.Current.CancellationToken));

    private Task<string> PathAsync(string id)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var subscription = await services.GetRequiredService<ISubscriptionManager>().FindByIdAsync(id, TestContext.Current.CancellationToken);

            return "subscriptions/card/" + services.GetRequiredService<SubscriptionCardService>().CreateToken(subscription);
        });

    private async Task<SitePage> OpenSiteAsync(string viewportName, bool signedIn)
    {
        if (_site.Host is null)
        {
            Assert.Skip("The journey seeds its subscription in the hosted site.");
        }

        var page = await _site.OpenAsync(Viewport.Named(viewportName), signedIn);
        await JourneySubscriptions.SetUpAsync(_site.Host);
        await _site.Host.EnableFeaturesAsync(ShellSettings.DefaultShellName, CheckoutConstants.Features.TestProvider);

        return page;
    }
}
