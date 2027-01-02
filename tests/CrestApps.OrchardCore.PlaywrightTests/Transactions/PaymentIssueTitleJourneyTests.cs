using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Transactions;

/// <summary>
/// A payment issue of another module's own kind, such as a payment provider's money that matches no order: the store reads
/// the module's title for it in Commerce › Payment issues, and marks it resolved.
/// </summary>
public sealed class PaymentIssueTitleJourneyTests
{
    private const string Title = "Money arrived that matches no order";

    private const string UntitledTitle = "A payment operation failed";

    private static readonly string[] _features =
    [
        CheckoutConstants.Features.TestProvider,
        TransactionsConstants.Features.Area,
    ];

    // The status filter of an admin list, whose select Orchard Core's bootstrap-select replaces with a button that shows no focus.
    private static readonly string[] _upstreamFindings = ["focus-visible: button \"Open\""];

    private readonly SiteFixture _site;

    public PaymentIssueTitleJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AnIssueOfAnotherModule_ShowsItsTitle_AndIsMarkedResolved(string viewportName)
    {
        // Arrange: a provider of another module recorded two issues of its own kind, one with a title and one without.
        if (_site.Host is null)
        {
            Assert.Skip("The journey records its payment issues in the hosted site.");
        }

        await using var store = await _site.OpenAsync(Viewport.Named(viewportName));
        await _site.Host.EnableFeaturesAsync(ShellSettings.DefaultShellName, _features);

        var titled = await RecordAsync(Title);
        var untitled = await RecordAsync(title: null);

        // Assert 1: both layouts of the list name the first as the module did, and the second as they did before.
        foreach (var layout in new[] { "List", "Grid" })
        {
            await OpenAsync(store, $"Admin/payment-issues?layout={layout}");

            await Expect(Row(store, layout, titled)).ToContainTextAsync(Title);
            await Expect(Row(store, layout, titled)).Not.ToContainTextAsync(UntitledTitle);
            await Expect(Row(store, layout, untitled)).ToContainTextAsync(UntitledTitle);
            await CheckAsync(store, $"payment-issue-title-{layout}");
        }

        // Act: the store marks the titled issue as resolved.
        await OpenAsync(store, "Admin/payment-issues?layout=List");

        var row = Row(store, "List", titled);
        await row.GetByLabel("What you did").FillAsync("Refunded by hand");
        await row.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Mark resolved" }).ClickAsync();
        await store.Page.GetByRole(AriaRole.Dialog).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Mark resolved" }).ClickAsync();

        // Assert 2
        await Expect(store.Page.Locator("body")).ToContainTextAsync("The payment issue was marked as resolved.");
        await Expect(Row(store, "List", titled)).ToHaveCountAsync(0);
        await CheckAsync(store, "payment-issue-title-resolved");
    }

    private static ILocatorAssertions Expect(ILocator locator)
        => Assertions.Expect(locator);

    private static ILocator Row(SitePage page, string layout, string message)
        => page.Page.Locator(layout == "List" ? ".admin-list li" : ".admin-list-grid-row").Filter(new LocatorFilterOptions { HasText = message });

    private static async Task OpenAsync(SitePage page, string path)
    {
        var response = await page.GotoAsync(path);

        Assert.True(response?.Ok, $"{path} answered {response?.Status}.");
    }

    private static async Task CheckAsync(SitePage page, string name)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(name);

        PageAssert.NoFindings(name, page, accessibility, ux, _upstreamFindings);
    }

    // Records an issue of this test only, and returns its message, which tells its row from the others.
    private async Task<string> RecordAsync(string title)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var message = $"Send back the money of transfer {suffix}, or match it to an order.";

        await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var recorded = await services.GetRequiredService<IPaymentIssueRecorder>().RecordAsync(
                new PaymentIssue
                {
                    Kind = "AcmeUnmatchedPayment",
                    Title = title,
                    Message = message,
                    ProviderKey = "acme",
                    ProviderReference = "transfer-" + suffix,
                    Amount = 12.5m,
                    Currency = "USD",
                },
                TestContext.Current.CancellationToken);

            Assert.True(recorded);
        });

        return message;
    }
}
