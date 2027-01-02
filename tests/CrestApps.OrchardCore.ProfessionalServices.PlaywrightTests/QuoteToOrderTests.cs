using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Settings;

namespace CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests;

/// <summary>
/// An accepted quote's product section becomes an order from the quote's page: staff pick **Order** in the
/// **Sections** card and convert, the card links to the order, and the order's page shows its products at the accepted
/// prices and the quote it came from. The quote's invoice then bills the rest of it, and the quote names the order.
/// </summary>
public sealed class QuoteToOrderTests
{
    private const string ProductType = "QuoteProduct";

    private readonly ProfessionalServicesSiteFixture _site;

    public QuoteToOrderTests(ProfessionalServicesSiteFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task AcceptedQuote_ProductSection_ConvertedToOrder()
    {
        _site.SkipWhenUnavailable();

        if (_site.Host is null)
        {
            Assert.Skip("The quote is seeded through the hosted site; a running site named by PROFESSIONAL_SERVICES_SITE_URL can't be seeded.");
        }

        // Arrange: a switch product, and an accepted quote with a hardware section of 3 switches at 120.00 less 5%, and
        // the installation at 1,900.00.
        var number = "SW-" + Guid.NewGuid().ToString("n")[..6].ToUpperInvariant();
        var quoteId = await _site.Host.InTenantAsync(_site.Tenant, async services =>
        {
            await services.GetRequiredService<IContentDefinitionManager>().AlterTypeDefinitionAsync(ProductType, type => type
                .Creatable()
                .Listable()
                .WithPart(nameof(ProductPart)));

            var contentManager = services.GetRequiredService<IContentManager>();
            var product = await contentManager.NewAsync(ProductType);

            product.DisplayText = "Switch " + number;
            product.Alter<ProductPart>(part =>
            {
                part.Price = 120m;
                part.Currency = "USD";
                part.Sku = number;
            });

            await contentManager.CreateAsync(product, VersionOptions.Published);

            var manager = services.GetRequiredService<IEstimateManager>();
            var quote = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            quote.Currency = "USD";
            quote.BillTo = new DocumentParty
            {
                Party = new PartyRef(PartyKinds.Account, "acc-ui-" + Guid.NewGuid().ToString("n")[..6]),
                Contact = new() { Name = "Fabrikam Ltd.", Email = "buyer@fabrikam.example" },
            };
            quote.Lines =
            [
                new DocumentLine { Id = "hardware", Kind = DocumentLineKind.Section, Name = "Hardware", Quantity = 0m },
                new DocumentLine { Id = "switch", Kind = DocumentLineKind.Item, ProductId = product.ContentItemId, Sku = number, Name = "Switch " + number, Quantity = 3m, UnitPrice = 120m, DiscountPercent = 5m },
                new DocumentLine { Id = "installation", Kind = DocumentLineKind.Section, Name = "Installation", Quantity = 0m },
                new DocumentLine { Id = "setup", Kind = DocumentLineKind.Service, Name = "Network setup", Quantity = 1m, UnitPrice = 1900m },
            ];

            await manager.CreateAsync(quote, TestContext.Current.CancellationToken);

            return quote.ItemId;
        });

        await _site.Host.InTenantAsync(_site.Tenant, services => services.GetRequiredService<IEstimateCommandService>().SendAsync(quoteId, TestContext.Current.CancellationToken));
        var accepted = await _site.Host.InTenantAsync(_site.Tenant, async services => await services.GetRequiredService<IEstimateCommandService>().AcceptAsync(quoteId, new EstimateAcceptanceRequest
        {
            Name = "Pat Doe",
            IpAddress = "203.0.113.9",
            Today = DateOnly.FromDateTime(services.GetRequiredService<global::OrchardCore.Modules.IClock>().UtcNow),
        }, TestContext.Current.CancellationToken));
        Assert.True(accepted.Succeeded, string.Join(" ", accepted.Errors));

        await using var staff = await _site.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = _site.SiteUrl.ToString() });
        var page = await staff.NewPageAsync();
        await SignInAsync(page);

        // Act: convert the hardware section to an order from the quote's page, then open the order.
        await page.GotoAsync($"Admin/estimates/Detail/{quoteId}");
        var section = page.Locator("form:has(input[name='sectionId'][value='hardware'])");
        await section.Locator("select[name='target']").SelectOptionAsync(OrderConstants.RecordKind);
        await section.Locator("button[type='submit']").ClickAsync();
        await page.WaitForURLAsync(url => url.Contains("/estimates/Detail/", StringComparison.OrdinalIgnoreCase));
        var detail = await page.Locator("body").InnerTextAsync();
        var link = page.Locator("li:has-text('Turned into Order') a").First;
        var linked = await link.CountAsync();

        if (linked > 0)
        {
            await link.ClickAsync();
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        }

        var order = await page.Locator("body").InnerTextAsync();

        // The order bills the switches, so the quote's invoice leaves them out.
        await page.GotoAsync($"Admin/estimates/Detail/{quoteId}");
        await page.GetByRole(AriaRole.Button, new() { Name = "Make the invoice" }).ClickAsync();
        await page.WaitForURLAsync(url => url.Contains("/invoices/Detail/", StringComparison.OrdinalIgnoreCase));
        var invoice = await page.Locator("body").InnerTextAsync();
        await page.GotoAsync($"Admin/estimates/Detail/{quoteId}");
        var invoiced = await page.Locator("body").InnerTextAsync();

        // Assert
        Assert.Contains("Turned into Order", detail, StringComparison.Ordinal);
        Assert.True(linked > 0, $"The quote's Sections card has no link to the order: {detail}");
        Assert.Contains("Switch " + number, order, StringComparison.Ordinal);
        Assert.Contains("3 × $114", order, StringComparison.Ordinal);
        Assert.Contains("$342", order, StringComparison.Ordinal);
        Assert.Contains("Made from section Hardware of accepted estimate", order, StringComparison.Ordinal);
        Assert.Contains("Network setup", invoice, StringComparison.Ordinal);
        Assert.Contains("$1,900.00", invoice, StringComparison.Ordinal);
        Assert.DoesNotContain("Switch " + number, invoice, StringComparison.Ordinal);
        Assert.Contains("Put on a draft invoice, without what is paid with its order: Hardware (order ", invoiced, StringComparison.Ordinal);
    }

    private async Task SignInAsync(IPage page)
    {
        await page.GotoAsync("Login");
        await page.Locator("input[name='LoginForm.UserName']").FillAsync(_site.UserName);
        await page.Locator("input[name='LoginForm.Password']").FillAsync(_site.Password);
        await page.Locator("form:has(input[name='LoginForm.UserName']) button[type='submit']").First.ClickAsync();
        await page.WaitForURLAsync(url => !url.Contains("/Login", StringComparison.OrdinalIgnoreCase));
    }
}
