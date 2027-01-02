using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Commerce.IntegrationTests;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Subscriptions;

/// <summary>
/// A customer buys a site in the store of a parent tenant, and the person who is to run it signs in to it.
/// </summary>
public sealed partial class BuyASiteJourneyTests : IClassFixture<SellerStoreFixture>
{
    private const string NewPassword = "Chosen-by-me-1!";

    // The status filter of an admin list, whose select Orchard Core's bootstrap-select replaces with a button that shows no focus.
    private static readonly string[] _upstreamFindings = ["focus-visible: button \"Any status\""];

    private readonly SellerStoreFixture _seller;

    public BuyASiteJourneyTests(SellerStoreFixture seller)
    {
        _seller = seller;
    }

    public static TheoryData<string> Viewports
        => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ACustomer_BuysASite_AndItsAdministratorSignsIn(string viewportName)
    {
        // Arrange
        var key = Guid.NewGuid().ToString("N")[..8];
        var (title, address, email) = ($"Élan Training {key}", $"elan-training-{key}", $"pat{key}@example.com");
        await using var customer = await _seller.OpenAsync(viewportName, isCustomer: true);

        // Act 1: the new-site step suggests an address, and refuses one the seller keeps.
        await customer.GotoAsync($"Subscription/Signup/{SoldSiteStore.PlanId}");
        await customer.Page.Locator("form[action*='/Subscription/Signup/'] button[type='submit']").First.ClickAsync();
        await customer.Page.GetByLabel("Site name").PressSequentiallyAsync(title);
        await Assertions.Expect(customer.Page.Locator("[data-site-address]")).ToHaveValueAsync(address);
        await Assertions.Expect(customer.Page.Locator("input[type='password']")).ToHaveCountAsync(0);
        await customer.Page.Locator("[data-site-address]").FillAsync("admin");
        await customer.Page.GetByLabel("E-mail").FillAsync(email);
        await customer.Page.GetByRole(AriaRole.Button, new() { Name = "Continue" }).ClickAsync();
        await Assertions.Expect(customer.Page.Locator(".field-validation-error, .text-danger:not(:empty)").First).ToBeVisibleAsync();
        await CheckAsync(customer, "buy-a-site-step-refused");
        await customer.Page.Locator("[data-site-address]").FillAsync(address);
        await customer.Page.GetByLabel("Name", new() { Exact = true }).FillAsync("Pat");
        await CheckAsync(customer, "buy-a-site-step");
        await customer.Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Dark });
        await CheckAsync(customer, "buy-a-site-step-dark");
        await customer.Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Light });
        await customer.Page.GetByRole(AriaRole.Button, new() { Name = "Continue" }).ClickAsync();

        // Act 2: the payment.
        await customer.Page.Locator(".checkout-payment-method").Filter(new() { HasText = "Test payment" }).ClickAsync();
        await customer.Page.Locator("#checkout-submit").ClickAsync();
        await customer.Page.WaitForURLAsync(url => url.Contains("/Confirmation/", StringComparison.OrdinalIgnoreCase));
        await Assertions.Expect(customer.Page.GetByText("We're creating your site now.")).ToBeVisibleAsync();
        await Assertions.Expect(customer.Page.GetByText($"we send {email} an e-mail")).ToBeVisibleAsync();
        await CheckAsync(customer, "buy-a-site-confirmation");

        // Assert 1: the customer sees it being created, and then ready at the address they chose.
        await customer.Page.GetByRole(AriaRole.Link, new() { Name = "Follow it under 'My sites'" }).ClickAsync();
        await Assertions.Expect(Row(customer, title)).ToContainTextAsync("Being created");
        await _seller.Store.RunProvisioningAsync();
        await customer.GotoAsync("Admin/my-sites");
        await Assertions.Expect(Row(customer, title)).ToContainTextAsync("Ready");
        await Assertions.Expect(Row(customer, title)).ToContainTextAsync(address);
        await CheckAsync(customer, "buy-a-site-my-sites");

        // Act 3: the person who is to run the site chooses a password.
        var link = Link().Match(Assert.Single(_seller.GetEmails(email))).Value;
        await using var person = await _seller.OpenSiteAsync(link, viewportName);
        await Assertions.Expect(person.Page.GetByRole(AriaRole.Heading, new() { Name = "Welcome to " + title })).ToBeVisibleAsync();
        await person.Page.Locator("#Password").FillAsync(NewPassword);
        await person.Page.Locator("#PasswordConfirmation").FillAsync(NewPassword);
        await person.Page.GetByRole(AriaRole.Button, new() { Name = "Save and continue" }).ClickAsync();
        await person.Page.WaitForURLAsync("**/Admin");

        // Assert 2: staff see it under the address too.
        await using var staff = await _seller.OpenAsync(viewportName, isCustomer: false);
        await staff.GotoAsync("Admin/provisioning");
        await Assertions.Expect(Row(staff, address)).ToContainTextAsync("Created");
        await CheckAsync(staff, "buy-a-site-provisioning");
        Assert.Empty(customer.Problems);
        Assert.Empty(person.Problems);
        Assert.Empty(staff.Problems);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ASeller_ChoosesWhatASiteStartsFrom(string viewportName)
    {
        // Arrange
        await using var page = await _seller.OpenAsync(viewportName, isCustomer: false);

        // Act
        await page.GotoAsync($"Admin/Contents/ContentItems/{SoldSiteStore.PlanId}/Edit");

        // Assert
        await Assertions.Expect(page.Page.GetByLabel("Site starts from")).ToHaveValueAsync("Blank");
        await Assertions.Expect(page.Page.GetByLabel("Feature profile")).ToHaveValueAsync("sold-site");
        await page.Page.GetByLabel("Site starts from").ScrollIntoViewIfNeededAsync();
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Add limit" }).ClickAsync();
        await page.Page.GetByLabel("Kind of limit").Last.FillAsync("Staff");
        await page.Page.GetByLabel("Limit", new() { Exact = true }).Last.FillAsync("5");
        await CheckAsync(page, "buy-a-site-plan-editor");
    }

    private static ILocator Row(SitePage page, string text)
        => page.Page.Locator(".admin-list li").Filter(new() { HasText = text });

    private static async Task CheckAsync(SitePage page, string name)
    {
        await page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync(), _upstreamFindings);
    }

    [GeneratedRegex(@"https?://\S+/site-administrator/\S+")]
    private static partial Regex Link();
}
