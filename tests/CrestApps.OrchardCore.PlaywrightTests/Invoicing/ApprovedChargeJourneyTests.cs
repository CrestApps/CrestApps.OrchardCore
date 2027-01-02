using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Invoicing;

/// <summary>
/// A person changes the price of a charge billing review approved: its page says what that does, and the charge waits for
/// the review again, with the change in its history.
/// </summary>
public sealed class ApprovedChargeJourneyTests
{
    private readonly SiteFixture _site;

    public ApprovedChargeJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports
        => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ChangingAnApprovedCharge_SendsItBackToTheReview(string viewportName)
    {
        // Arrange
        if (_site.Host is null)
        {
            Assert.Skip("The journey seeds its charge in the hosted site.");
        }

        await using var admin = await _site.OpenAsync(Viewport.Named(viewportName));
        await _site.Host.EnableFeaturesAsync(ShellSettings.DefaultShellName, InvoicingConstants.Features.Billing);
        var chargeId = await InTenantAsync(async services =>
        {
            var token = TestContext.Current.CancellationToken;
            var manager = services.GetRequiredService<IBillableItemManager>();
            var charge = await manager.NewAsync(cancellationToken: token);
            charge.Party = new PartyRef(PartyKinds.Account, "contoso-" + Guid.NewGuid().ToString("N")[..8]);
            charge.PartyName = "Contoso";
            charge.Kind = DocumentLineKind.Service;
            charge.Date = new DateOnly(2026, 11, 2);
            charge.Description = "Remote support";
            charge.Quantity = 2m;
            charge.UnitCost = 100m;
            charge.Currency = "USD";
            await manager.CreateAsync(charge, token);

            return charge.ItemId;
        });
        await InTenantAsync(services => services.GetRequiredService<IBillingReviewService>().ApproveAsync([chargeId], new BillingReviewer("reviewer", "Rita Reviewer"), TestContext.Current.CancellationToken));

        // Act
        var response = await admin.GotoAsync($"Admin/commerce/unbilled-charges/edit/{chargeId}");
        Assert.True(response?.Ok, $"The charge answered {response?.Status}.");
        await Assertions.Expect(admin.Page.GetByText("Billing review approved this charge.")).ToBeVisibleAsync();
        await CheckAsync(admin, "approved-charge-edit");
        await admin.Page.Locator("input[name$='UnitCost']").FillAsync("150");
        await admin.Page.Locator(".action-bar-bottom button[type='submit']").First.ClickAsync();
        await admin.Page.WaitForURLAsync(url => !url.Contains($"/edit/{chargeId}", StringComparison.Ordinal));
        await admin.GotoAsync($"Admin/commerce/billing-review/item/{chargeId}");
        await CheckAsync(admin, "approved-charge-back-in-review");
        var charge = await InTenantAsync(async services => await services.GetRequiredService<IBillableItemManager>().FindByIdAsync(chargeId, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(BillableReviewState.Pending, charge.EffectiveReviewState);
        Assert.Equal(300m, charge.Amount);
        Assert.Equal(BillableReviewActions.Edit, charge.Adjustments[^1].Action);
    }

    private static async Task CheckAsync(SitePage page, string name)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(name);

        PageAssert.NoFindings(name, page, accessibility, ux);
    }

    private Task<T> InTenantAsync<T>(Func<IServiceProvider, Task<T>> work)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, work);
}
