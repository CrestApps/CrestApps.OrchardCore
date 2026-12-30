using CrestApps.Core.Services;
using CrestApps.OrchardCore.Customers.Core.Models;
using CrestApps.OrchardCore.Customers.Core.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Customers;

/// <summary>
/// A store whose tax rules tell businesses from consumers learns from its setup guide that a business customer's tax number
/// isn't verified, and goes from there to its business customers.
/// </summary>
public sealed class BusinessTaxNumbersJourneyTests
{
    private readonly SiteFixture _site;

    public BusinessTaxNumbersJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task TheSetupGuide_LeadsToTheBusinessCustomersToVerify(string viewportName)
    {
        // Arrange
        await AddUnverifiedBusinessAsync();
        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));

        // Act
        await page.GotoAsync("Admin/commerce/setup?step=business-tax-numbers");

        // Assert
        var step = page.Page.Locator("#setup-business-tax-numbers");
        await Assertions.Expect(step).ToContainTextAsync("They are taxed as consumers until you check their number");
        await page.ScreenshotAsync("business-tax-numbers-step");
        PageAssert.NoFindings("store setup", page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync());

        await step.GetByRole(AriaRole.Link, new() { Name = "Business customers" }).ClickAsync();
        await Assertions.Expect(page.Page.GetByText("Journey Trading").First).ToBeVisibleAsync();
        await page.ScreenshotAsync("business-tax-numbers-customers");
        Assert.Empty(page.Problems);
    }

    private async Task AddUnverifiedBusinessAsync()
    {
        if (_site.Host is null)
        {
            Assert.Skip("The test adds its customer on the hosted site.");
        }

        // Checkout brings the setup guide, which is only enabled as a dependency.
        await _site.Host.EnableFeaturesAsync(ShellSettings.DefaultShellName, "CrestApps.OrchardCore.Checkout", "CrestApps.OrchardCore.Customers", "CrestApps.OrchardCore.Taxation");

        await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var customers = services.GetRequiredService<ICustomerStore>();

            if ((await customers.PageAsync(new CustomerQuery { Search = "Journey Trading" }, 0, 1)).Count > 0)
            {
                return true;
            }

            await customers.CreateAsync(new Customer
            {
                ItemId = "journeytrading000000000001",
                Kind = CustomerKind.Business,
                CompanyName = "Journey Trading",
                Email = "accounts@journey-trading.example",
                TaxId = "DE123456789",
                CreatedUtc = DateTime.UtcNow,
                LastActivityUtc = DateTime.UtcNow,
            });

            await services.GetRequiredService<INamedCatalog<TaxRule>>().CreateAsync(new TaxRule
            {
                ItemId = "journeyreversecharge000001",
                Name = "journey-reverse-charge",
                ReverseCharge = true,
                Rate = 0.19m,
            });

            return true;
        });
    }
}
