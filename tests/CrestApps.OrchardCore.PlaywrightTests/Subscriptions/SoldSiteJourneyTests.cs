using CrestApps.OrchardCore.Commerce.IntegrationTests;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Subscriptions;

/// <summary>
/// A customer buys a site and pays for it: 'My sites' shows it being created and then ready to open, and 'Site
/// provisioning' shows staff that it was created. A site its job could not be shown to have finished is closed by staff
/// with 'Mark as created'. A site the store's rules refuse needs their attention: they close it the same way or give it up,
/// which leaves them the refund to make.
/// </summary>
public sealed class SoldSiteJourneyTests
{
    // The status filter of an admin list, whose select Orchard Core's bootstrap-select replaces with a button that shows no focus.
    private static readonly string[] _upstreamFindings = ["focus-visible: button \"Any status\""];
    private static readonly string[] _filteredFindings = ["focus-visible: button \"Needs attention\""];

    private static readonly SemaphoreSlim _setUp = new(1, 1);
    private static bool _isSetUp;

    private readonly SiteFixture _site;

    public SoldSiteJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ASiteACustomerPaidFor_IsReadyToOpen_AndCreatedForStaff(string viewportName)
    {
        // Arrange
        var viewport = await SetUpAsync(viewportName);
        await using var customer = await SignInCustomerAsync(viewport);

        // Act 1: the customer buys the site.
        var job = await BuyAsync(customer);

        // Assert 1: it is on its way.
        await OpenAsync(customer, "Admin/my-sites");
        await Expect(Row(customer, job.TenantTitle)).ToContainTextAsync("Being created");
        await CheckAsync(customer, "sold-site-my-sites-being-created");

        // Act 2: the site is built.
        await SoldSiteStore.RunProvisioningAsync(_site.Host);

        // Assert 2: staff see it as created, on the first attempt.
        await using var staff = await _site.OpenAsync(viewport);
        await OpenAsync(staff, "Admin/provisioning");
        await Expect(Row(staff, job.TenantName)).ToContainTextAsync("Created");
        await Expect(Row(staff, job.TenantName)).ToContainTextAsync("1 attempt");
        await CheckAsync(staff, "sold-site-provisioning-created");

        // Assert 3: the customer opens it from the list.
        await OpenAsync(customer, "Admin/my-sites");
        await Expect(Row(customer, job.TenantTitle)).ToContainTextAsync("Ready");
        await CheckAsync(customer, "sold-site-my-sites-ready");

        var open = Row(customer, job.TenantTitle).GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Open" });
        var response = await customer.GotoAsync((await open.GetAttributeAsync("href")).TrimStart('/') + "/Login");
        Assert.True(response?.Ok, $"The new site answered {response?.Status}.");
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ASiteNothingShowsTheJobFinished_IsClosedByStaff_AndReadyForTheCustomer(string viewportName)
    {
        // Arrange: the site exists, and its job was not recorded.
        var viewport = await SetUpAsync(viewportName);
        await using var customer = await SignInCustomerAsync(viewport);
        var job = await BuyAsync(customer);

        await SoldSiteStore.RunProvisioningAsync(_site.Host);
        await SoldSiteStore.ForgetSiteAsync(_site.Host, job, attempts: 4);
        await SoldSiteStore.RemoveSetUpMarkAsync(_site.Host, job.TenantName);
        await SoldSiteStore.RunProvisioningAsync(_site.Host);

        // Assert 1: the job is left to staff and says what to do; the customer is told to ask for help.
        await using var staff = await _site.OpenAsync(viewport);
        await OpenAsync(staff, "Admin/provisioning");
        await Expect(Row(staff, job.TenantName)).ToContainTextAsync("Abandoned");
        await Expect(Row(staff, job.TenantName)).ToContainTextAsync("use 'Mark as created'");
        await CheckAsync(staff, "sold-site-provisioning-abandoned");

        // Act
        await Row(staff, job.TenantName).GetByLabel("Site URL").FillAsync(new Uri(_site.SiteUrl, job.Prefix).ToString());
        await Row(staff, job.TenantName).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Mark as created" }).ClickAsync();
        await Expect(staff.Page.GetByRole(AriaRole.Dialog)).ToContainTextAsync($"Is the site {job.TenantName} set up, and is it this customer's?");
        await staff.Page.GetByRole(AriaRole.Dialog).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Mark as created" }).ClickAsync();

        // Assert 2
        await Expect(staff.Page.Locator("body")).ToContainTextAsync("The job was marked as created.");
        await Expect(staff.Page.Locator("body")).Not.ToContainTextAsync("it isn't linked to the subscription");
        await Expect(Row(staff, job.TenantName)).Not.ToContainTextAsync("Abandoned");
        await CheckAsync(staff, "sold-site-provisioning-marked-created");

        await OpenAsync(customer, "Admin/my-sites");
        await Expect(Row(customer, job.TenantTitle)).ToContainTextAsync("Ready");
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ASiteTheStoreRefuses_NeedsAttention_AndIsClosedOrGivenUpByStaff(string viewportName)
    {
        // Arrange: the store's owner reserves the prefixes after the customer paid.
        var viewport = await SetUpAsync(viewportName);
        await using var customer = await SignInCustomerAsync(viewport);
        var handMade = await BuyAsync(customer);
        var givenUp = await BuyAsync(customer);

        await SoldSiteStore.ReservePrefixAsync(_site.Host, handMade.Prefix);
        await SoldSiteStore.ReservePrefixAsync(_site.Host, givenUp.Prefix);
        await SoldSiteStore.RunProvisioningAsync(_site.Host);

        // Assert 1: staff find them by their status, with what to do. They are not listed as merely retrying.
        await using var staff = await _site.OpenAsync(viewport);
        await OpenAsync(staff, "Admin/provisioning?status=Failed");
        await Expect(Row(staff, givenUp.TenantName)).ToHaveCountAsync(0);

        await OpenAsync(staff, "Admin/provisioning?status=NeedsAttention&layout=Grid");
        await Expect(staff.Page.Locator(".admin-list-grid-row").Filter(new LocatorFilterOptions { HasText = givenUp.TenantName })).ToContainTextAsync("Needs attention");
        await CheckAsync(staff, "sold-site-provisioning-needs-attention-grid", _filteredFindings);

        await OpenAsync(staff, "Admin/provisioning?status=NeedsAttention&layout=List");
        await Expect(Row(staff, givenUp.TenantName)).ToContainTextAsync("Needs attention since");
        await Expect(Row(staff, givenUp.TenantName)).ToContainTextAsync("not allowed by the store's onboarding rules");
        await Expect(Row(staff, givenUp.TenantName).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Retry now" })).ToBeVisibleAsync();
        await CheckAsync(staff, "sold-site-provisioning-needs-attention", _filteredFindings);

        // Act 1: one was created by hand.
        await ConfirmAsync(staff, handMade.TenantName, "Mark as created");

        // Assert 2
        await Expect(staff.Page.Locator("body")).ToContainTextAsync("The job was marked as created.");
        await Expect(Row(staff, handMade.TenantName)).Not.ToContainTextAsync("Needs attention");

        // Act 2: the other is given up, with the keyboard.
        await Row(staff, givenUp.TenantName).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Abandon site" }).PressAsync("Enter");
        await Expect(staff.Page.GetByRole(AriaRole.Dialog)).ToContainTextAsync("Nothing is refunded by itself: refund its customer if they paid anything");
        await staff.Page.GetByRole(AriaRole.Dialog).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Abandon site" }).PressAsync("Enter");

        // Assert 3: staff are left the refund, and the customer is told to ask for help.
        await Expect(staff.Page.Locator("body")).ToContainTextAsync("Nothing was refunded: refund its customer yourself.");
        await Expect(Row(staff, givenUp.TenantName)).ToContainTextAsync("Abandoned");
        await CheckAsync(staff, "sold-site-provisioning-given-up");

        await OpenAsync(staff, "Admin/payment-issues");
        await Expect(Row(staff, givenUp.TenantName)).ToContainTextAsync("check what its customer paid for it");
        await staff.ScreenshotAsync("sold-site-payment-issue");

        await OpenAsync(customer, "Admin/my-sites");
        await Expect(Row(customer, givenUp.TenantTitle)).ToContainTextAsync("Needs help");
        await Expect(Row(customer, handMade.TenantTitle)).ToContainTextAsync("Ready");
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ASiteThatIsPaidFor_IsCreated_WhenStaffGiveItUpWaitingForItsPayment(string viewportName)
    {
        // Arrange: the payment was recorded while nothing here was told of it.
        var viewport = await SetUpAsync(viewportName);
        await using var customer = await SignInCustomerAsync(viewport);
        var job = await BuyAsync(customer, payLater: true);
        await SoldSiteStore.PayUnnoticedAsync(_site.Host, job);

        await using var staff = await _site.OpenAsync(viewport);
        await OpenAsync(staff, "Admin/provisioning");
        await Expect(Row(staff, job.TenantName)).ToContainTextAsync("Waiting for payment");

        // Act
        await ConfirmAsync(staff, job.TenantName, "Abandon site");

        // Assert
        await Expect(staff.Page.Locator("body")).ToContainTextAsync("The site was not abandoned, because it is paid for.");
        await Expect(Row(staff, job.TenantName)).Not.ToContainTextAsync("Abandoned");
        await CheckAsync(staff, "sold-site-provisioning-paid-not-abandoned");

        await SoldSiteStore.RunProvisioningAsync(_site.Host);
        await OpenAsync(staff, "Admin/provisioning");
        await Expect(Row(staff, job.TenantName)).ToContainTextAsync("Created");
    }

    private static ILocatorAssertions Expect(ILocator locator)
        => Assertions.Expect(locator);

    private static ILocator Row(SitePage page, string text)
        => page.Page.Locator(".admin-list li").Filter(new LocatorFilterOptions { HasText = text });

    private static async Task OpenAsync(SitePage page, string path)
    {
        var response = await page.GotoAsync(path);

        Assert.True(response?.Ok, $"{path} answered {response?.Status}.");
    }

    // Presses a button of a job's row, and the button of the same name in the confirmation.
    private static async Task ConfirmAsync(SitePage page, string siteName, string button)
    {
        await Row(page, siteName).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = button }).ClickAsync();
        await page.Page.GetByRole(AriaRole.Dialog).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = button }).ClickAsync();
    }

    private static async Task CheckAsync(SitePage page, string name, IEnumerable<string> upstreamFindings = null)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(name);

        PageAssert.NoFindings(name, page, accessibility, ux, upstreamFindings ?? _upstreamFindings);
    }

    // Buys a site of this test only through the store's checkout.
    private async Task<TenantProvisioningJob> BuyAsync(SitePage customer, bool payLater = false)
    {
        var name = "site" + Guid.NewGuid().ToString("N")[..8];
        var page = customer.Page;

        await OpenAsync(customer, $"Subscription/Signup/{SoldSiteStore.PlanId}");
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Continue to checkout" }).ClickAsync();

        await page.GetByLabel("Site name").FillAsync(name);
        await page.GetByLabel("Site title").FillAsync("Bakery " + name);
        await page.GetByLabel("User name").FillAsync("owner");
        await page.GetByLabel("Email").FillAsync("owner@example.com");
        await page.GetByLabel("Password", new PageGetByLabelOptions { Exact = true }).FillAsync(TestSiteLogin.Password);
        await page.GetByLabel("Confirm password").FillAsync(TestSiteLogin.Password);
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Continue" }).ClickAsync();
        await page.Locator(".checkout-payment-method").Filter(new LocatorFilterOptions { HasText = payLater ? "Pay later" : "Test payment" }).ClickAsync();

        // The button's words follow the method: paying later places the order.
        await page.Locator("#checkout-submit").ClickAsync();
        await page.WaitForURLAsync(url => url.Contains("/Confirmation/", StringComparison.OrdinalIgnoreCase));

        var checkoutId = new Uri(page.Url).Segments[^1];

        return await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, services => services.GetRequiredService<ITenantProvisioningJobStore>()
            .GetByCheckoutSessionAsync(checkoutId, TestContext.Current.CancellationToken));
    }

    private async Task<SitePage> SignInCustomerAsync(Viewport viewport)
    {
        var name = "buyer" + Guid.NewGuid().ToString("N")[..8];
        await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, services => OrchardTestHost.CreateUserAsync(services, name));

        var page = await _site.OpenAsync(viewport, signedIn: false);
        await page.SignInAsync(name, TestSiteLogin.Password);

        return page;
    }

    // The store the journeys buy from, set up once for the run.
    private async Task<Viewport> SetUpAsync(string viewportName)
    {
        if (_site.SkipReason is not null)
        {
            Assert.Skip(_site.SkipReason);
        }

        if (_site.Host is null)
        {
            Assert.Skip("The journey seeds its store in the hosted site.");
        }

        await _setUp.WaitAsync(TestContext.Current.CancellationToken);

        try
        {
            if (!_isSetUp)
            {
                await _site.Host.EnableFeaturesAsync(ShellSettings.DefaultShellName, SoldSiteStore.Features);
                await SoldSiteStore.SeedAsync(_site.Host);

                _isSetUp = true;
            }
        }
        finally
        {
            _setUp.Release();
        }

        return Viewport.Named(viewportName);
    }
}
