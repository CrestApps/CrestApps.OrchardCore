using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.PlaywrightTests.Invoicing;

/// <summary>
/// The statement of a period for a customer whose invoice was split into a payment schedule: it lists what was paid on the
/// parts, and not the debt they replaced. The address to send it to can be typed at phone width.
/// </summary>
public sealed class StatementJourneyTests
{
    private static readonly string[] _features =
    [
        SubscriptionConstants.Features.Installments,
        InvoicingConstants.Features.Area,
        InvoicingConstants.Features.Collections,
    ];

    private readonly SiteFixture _site;

    public StatementJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task APeriodsStatement_OfAnInvoicePaidInParts_ListsWhatWasPaidOnTheParts(string viewportName)
    {
        // Arrange
        if (_site.Host is null)
        {
            Assert.Skip("The journey seeds its invoice in the hosted site.");
        }

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));

        await _site.Host.EnableFeaturesAsync(ShellSettings.DefaultShellName, _features);

        var customer = new PartyRef(PartyKinds.User, "statement-" + viewportName.ToLowerInvariant());
        await SeedAsync(customer);

        // Act
        var response = await page.GotoAsync($"Admin/statements?Party={customer}&Kind={InvoiceStatementKind.Activity}&Currency=USD");

        // Assert
        Assert.True(response?.Ok, $"The statement answered {response?.Status}.");

        var statement = page.Page.Locator(".card", new PageLocatorOptions { Has = page.Page.Locator("[name='SendTo']") }).Last;
        await Assertions.Expect(statement).ToContainTextAsync("Payment, thank you");
        await Assertions.Expect(statement).ToContainTextAsync("$200.00");
        await Assertions.Expect(statement).Not.ToContainTextAsync("Canceled");

        var address = await page.Page.Locator("[name='SendTo']").BoundingBoxAsync();
        Assert.True(address.Width >= 150, $"The address box is {address.Width} pixels wide.");

        // The totals stand below the lines, so a phone shows them without scrolling the table sideways.
        var total = await page.Page.Locator("table.w-auto.ms-auto tr").Last.BoundingBoxAsync();
        Assert.NotNull(total);
        Assert.True(total.X >= 0 && total.X + total.Width <= page.Page.ViewportSize.Width, $"The last total ends at {total.X + total.Width} on a screen of {page.Page.ViewportSize.Width} pixels.");

        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync("statement-of-a-period");
        PageAssert.NoFindings("statement-of-a-period", page, accessibility, ux);
    }

    // An invoice of 300 in three parts, of which the first is paid.
    private async Task SeedAsync(PartyRef customer)
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var invoiceId = await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var manager = services.GetRequiredService<IInvoiceManager>();
            var today = DateOnly.FromDateTime((await services.GetRequiredService<ILocalClock>().GetLocalNowAsync()).DateTime);
            var invoice = await manager.NewAsync(cancellationToken: cancellationToken);

            invoice.Currency = "USD";
            invoice.BillTo = new DocumentParty { Party = customer, Contact = new ContactInfo { Name = "Alex Buyer", Email = "alex@example.com" } };
            invoice.Lines.Add(new DocumentLine { Id = "line-1", Name = "Consulting", Quantity = 1m, UnitPrice = 300m });
            invoice.Schedule = [.. Enumerable.Range(1, 3).Select(month => new InvoiceInstallment { DueDate = today.AddMonths(month), Amount = 100m })];

            await manager.CreateAsync(invoice, cancellationToken);

            return invoice.ItemId;
        });

        await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var issued = await services.GetRequiredService<IInvoiceCommandService>().IssueAsync(invoiceId, cancellationToken);
            Assert.True(issued.Succeeded, string.Join(" ", issued.Errors));

            return true;
        });

        await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var invoice = await services.GetRequiredService<IInvoiceManager>().FindByIdAsync(invoiceId, cancellationToken);
            Assert.False(string.IsNullOrEmpty(invoice.InstallmentPlanId), "The invoice was not split into its parts.");

            var paid = await services.GetRequiredService<ITransactionCommandService>()
                .RecordPaymentAsync(invoice.Schedule[0].TransactionId, new TransactionPaymentRequest { Amount = 100m }, cancellationToken);
            Assert.True(paid.Succeeded, string.Join(" ", paid.Errors));

            return true;
        });
    }
}
