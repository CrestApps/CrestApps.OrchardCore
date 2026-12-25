using CrestApps.OrchardCore.Agreements.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Psa.PlaywrightTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.Psa.PlaywrightTests;

/// <summary>
/// Workflow W1 to the agreement in the browser (WP07-T06): the quote editor offers the quote options, staff send the
/// quote and share its link, the customer chooses an option and signs on the public page, which shows no cost, and the
/// quote's page shows the signature and the agreement its recurring section became.
/// </summary>
public sealed class QuoteToAgreementTests
{
    private readonly PsaSiteFixture _site;

    public QuoteToAgreementTests(PsaSiteFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task Quote_SentSignedAndConvertedToAgreement()
    {
        _site.SkipWhenUnavailable();

        if (_site.Host is null)
        {
            Assert.Skip("The quote is seeded through the hosted site; a running site named by PSA_SITE_URL can't be seeded.");
        }

        // Arrange: a draft quote with a firewall costing 37.13, an optional battery backup and managed services.
        var quoteId = await _site.Host.InTenantAsync(_site.Tenant, async services =>
        {
            var manager = services.GetRequiredService<IEstimateManager>();
            var quote = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            quote.Currency = "USD";
            quote.BillTo = new DocumentParty { Party = new PartyRef(PartyKinds.Account, "acc-ui-" + Guid.NewGuid().ToString("n")[..6]), Contact = new() { Name = "Fabrikam Ltd." } };
            quote.Lines =
            [
                new DocumentLine { Id = "fw", Kind = DocumentLineKind.Item, Name = "Firewall", Quantity = 1m, UnitPrice = 1000m, EstimateOptions = new EstimateLineOptions { UnitCost = 37.13m } },
                new DocumentLine { Id = "ups", Kind = DocumentLineKind.Item, Name = "Battery backup", Quantity = 1m, UnitPrice = 200m, EstimateOptions = new EstimateLineOptions { Optional = true, Selected = false } },
                new DocumentLine { Id = "services", Kind = DocumentLineKind.Section, Name = "Managed services", Quantity = 0m, EstimateOptions = new EstimateLineOptions { ConversionTarget = AgreementInvoicingConstants.DraftAgreementTarget } },
                new DocumentLine { Id = "ws", Kind = DocumentLineKind.Recurring, Name = "Workstation support", Quantity = 10m, UnitPrice = 75m, EstimateOptions = new EstimateLineOptions { Recurrence = new EstimateRecurrence { TermMonths = 12 } } },
            ];

            await manager.CreateAsync(quote, TestContext.Current.CancellationToken);

            return quote.ItemId;
        });

        await using var staff = await _site.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = _site.SiteUrl.ToString() });
        var page = await staff.NewPageAsync();
        await SignInAsync(page);

        // Act: the editor, then send it and take its link.
        var editor = await page.GotoAsync($"Admin/estimates/Edit/{quoteId}");
        Assert.True(editor?.Ok, $"The quote editor answered {editor?.Status}.");
        var quoteOptions = await page.Locator("[data-line-quote]").CountAsync();
        var labor = await page.Locator("select[name$='.Kind'] option[value='Labor']").CountAsync();

        await page.GotoAsync($"Admin/estimates/Detail/{quoteId}");
        await page.Locator($"form[action*='/estimates/Send/{quoteId}'] button[type='submit']").First.ClickAsync();
        await page.WaitForURLAsync(url => url.Contains("/estimates/Detail/", StringComparison.OrdinalIgnoreCase));
        var shareUrl = await page.Locator("input[aria-label='Link for the customer']").InputValueAsync();

        // The customer adds the battery backup and signs.
        await using var customer = await _site.Browser.NewContextAsync();
        var publicPage = await customer.NewPageAsync();
        await publicPage.GotoAsync(shareUrl);
        await publicPage.Locator("input[name='selected'][value='ups']").CheckAsync();
        await publicPage.Locator("button[formaction*='/choose']").ClickAsync();
        await publicPage.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var publicText = await publicPage.Locator("body").InnerTextAsync();
        await publicPage.Locator("#estimate-accept-name").FillAsync("Pat Doe");
        await publicPage.Locator("#estimate-accept-agree").CheckAsync();
        await publicPage.Locator("button:has-text('Accept and sign')").ClickAsync();
        await publicPage.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var signedText = await publicPage.Locator("body").InnerTextAsync();

        await page.GotoAsync($"Admin/estimates/Detail/{quoteId}");
        var detail = await page.Locator("body").InnerTextAsync();

        // Assert
        Assert.True(quoteOptions > 0, "The quote editor has no quote options.");
        Assert.True(labor > 0, "The quote editor offers no Labor line kind.");
        Assert.False(string.IsNullOrEmpty(shareUrl), $"No share link on the quote's page: {detail}");
        Assert.Contains("Battery backup", publicText, StringComparison.Ordinal);
        Assert.DoesNotContain("37.13", publicText, StringComparison.Ordinal);
        Assert.Contains("Accepted and signed by Pat Doe", signedText, StringComparison.Ordinal);
        Assert.Contains("By Pat Doe", detail, StringComparison.Ordinal);
        Assert.Contains("Turned into Draft Agreement", detail, StringComparison.Ordinal);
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
