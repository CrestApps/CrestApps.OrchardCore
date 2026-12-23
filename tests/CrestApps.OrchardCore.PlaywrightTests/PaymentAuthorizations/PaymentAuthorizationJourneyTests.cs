using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PaymentAuthorizations;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell;
using OrchardCore.Users.Models;
using OrchardCore.Users.Services;

namespace CrestApps.OrchardCore.PlaywrightTests.PaymentAuthorizations;

/// <summary>
/// A payer finds an authorization on their page, signs it on a phone or a computer, sees it in force and revokes it;
/// staff ask for one, list them and see one with its evidence. Every page passes the page checks at both viewports.
/// </summary>
public sealed class PaymentAuthorizationJourneyTests
{
    // Real names of accounts and plans are long, and none may make the page wider than a phone.
    private const string LongCoverage = "Invoices for the Contoso premium support plan with on-site visits, spare parts and extended hours, reference CONTOSO_PREMIUM_SUPPORT_PLAN_2027_EXTENDED_HOURS";

    // A select picker shows no focus in Orchard Core's admin theme: the picker's style takes the outline away and the
    // theme's takes the shadow that replaces it, as on Admin/Features.
    private static readonly string[] _pickerFocus =
    [
        "focus-visible: button \"All statuses\"",
        "focus-visible: button \"All payment methods\"",
        "focus-visible: button \"Choose who pays\"",
    ];

    private readonly SiteFixture _site;

    public PaymentAuthorizationJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports
    {
        get
        {
            var data = new TheoryData<string>();

            foreach (var viewport in Viewport.All)
            {
                data.Add(viewport.Name);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task APayerSigns_SeesItInForce_AndRevokesIt(string viewportName)
    {
        // Arrange
        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));
        var requested = await RequestAsync();
        var id = requested.Authorization.ItemId;
        var status = page.Page.Locator("[data-payment-authorization-status]");

        // Act and assert: the list, then the authorization that waits.
        await CheckAsync(page, "payment-authorizations", $"Payer-authorizations-{viewportName}");
        await page.Page.Locator($"[data-payment-authorization='{id}'] a.btn").ClickAsync();
        await page.Page.WaitForURLAsync($"**/payment-authorizations/{id}");
        await CheckAsync(page, null, $"Payer-authorization-waiting-{viewportName}");
        Assert.Equal(nameof(PaymentAuthorizationStatus.Pending), await status.GetAttributeAsync("data-payment-authorization-status"));

        // What it really covers, with the description beside it, the site's money format and values that start with a capital.
        var terms = await page.Page.Locator("[data-payment-authorization-terms]").InnerTextAsync();
        Assert.StartsWith("Only this record: ", await page.Page.Locator("[data-payment-authorization-coverage]").InnerTextAsync(), StringComparison.Ordinal);
        Assert.Contains(LongCoverage, terms, StringComparison.Ordinal);
        Assert.Contains("1,250.00", terms, StringComparison.Ordinal);
        Assert.Contains("At most once in each calendar month", terms, StringComparison.Ordinal);

        // The signing page of Signatures.
        await page.Page.Locator("form[action$='/review'] button[type=submit]").ClickAsync();
        await page.Page.Locator("[data-signature-form]").WaitForAsync();
        Assert.Contains("1,250.00", await page.Page.Locator(".signature-document").InnerTextAsync(), StringComparison.Ordinal);
        await CheckAsync(page, null, $"Payer-authorization-sign-{viewportName}");
        await page.Page.Locator("#method-typed").CheckAsync();
        await page.Page.Locator("#TypedName").FillAsync("Pat Payer");
        await page.Page.Locator("#Agree").CheckAsync();
        await page.Page.Locator("[data-signature-form] button[type=submit]").ClickAsync();
        await page.Page.Locator("[data-signature-page='Signed']").WaitForAsync();

        // In force.
        await CheckAsync(page, $"payment-authorizations/{id}", $"Payer-authorization-active-{viewportName}");
        Assert.Equal(nameof(PaymentAuthorizationStatus.Active), await status.GetAttributeAsync("data-payment-authorization-status"));
        Assert.Equal(requested.Authorization.Text.ReplaceLineEndings("\n"), (await page.Page.Locator("[data-payment-authorization-text]").TextContentAsync())?.ReplaceLineEndings("\n").Trim());

        // Revoking asks for the confirmation, then takes effect.
        var revoke = page.Page.Locator("[data-payment-authorization-revoke]");
        await revoke.Locator("button[type=submit]").ClickAsync();
        await page.Page.Locator("[data-payment-authorization-revoke] .field-validation-error, [data-payment-authorization-revoke] .text-danger:not(:empty)").First.WaitForAsync();
        await CheckAsync(page, null, $"Payer-authorization-confirm-{viewportName}");
        await page.Page.Locator("#Reason").FillAsync("The plan ended.");
        await page.Page.Locator("#Confirm").CheckAsync();
        await revoke.Locator("button[type=submit]").ClickAsync();
        await page.Page.Locator($"[data-payment-authorization-status='{nameof(PaymentAuthorizationStatus.Revoked)}']").WaitForAsync();
        await CheckAsync(page, null, $"Payer-authorization-revoked-{viewportName}");
        Assert.Equal(0, await revoke.CountAsync());
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task StaffAskForOne_AndSeeItInTheList_AndOnItsPage(string viewportName)
    {
        // Arrange
        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));
        var payer = await GetAdminAsync();
        var coverage = $"Support plan {Random.Shared.Next(1000, 9999)}-{Random.Shared.Next(100, 999)}";

        // Act and assert: the form, with the choices that open more fields.
        await CheckAsync(page, "Admin/payment-authorizations/request", $"Admin-authorization-request-{viewportName}");
        Assert.True(await page.Page.Locator("[data-payment-authorization-count]").IsVisibleAsync());
        await page.Page.Locator("#Frequency").SelectOptionAsync(nameof(PaymentAuthorizationFrequency.Once));
        Assert.False(await page.Page.Locator("[data-payment-authorization-count]").IsVisibleAsync());
        await page.Page.Locator("#Rail").SelectOptionAsync(PaymentAuthorizationsConstants.Rails.Card);
        Assert.False(await page.Page.Locator("[data-payment-authorization-bank]").IsVisibleAsync());

        // The picker adds what its search found as an option and selects it.
        await page.Page.EvaluateAsync("value => document.querySelector('select[name=Payer]').add(new Option('Administrator', value, true, true))", payer.ToString());
        await page.Page.Locator("#MethodLabel").FillAsync("Contoso Card");
        await page.Page.Locator("#Last4").FillAsync("4242");
        await page.Page.Locator("#MethodReference").FillAsync("pm_contoso_card");
        await page.Page.Locator("#SourceDescription").FillAsync(coverage);
        await page.Page.Locator("#MaxAmount").FillAsync("250");
        await page.Page.Locator("#SignerName").FillAsync("Pat Payer");
        await page.Page.Locator("#SignerEmail").FillAsync("pat@example.com");
        await page.Page.Locator("#SendEmail").UncheckAsync();
        await page.Page.Locator(".action-bar-bottom button[type=submit]").ClickAsync();

        var link = page.Page.Locator("[data-payment-authorization-sign-url]");
        await link.WaitForAsync();
        await CheckAsync(page, null, $"Admin-authorization-link-{viewportName}");
        Assert.Contains("/sign/", await link.InputValueAsync(), StringComparison.Ordinal);

        // The authorization, then the list of this payer.
        await page.Page.Locator(".action-bar-bottom a.btn-primary").ClickAsync();
        await page.Page.Locator("[data-payment-authorization-terms]").WaitForAsync();
        await CheckAsync(page, null, $"Admin-authorization-waiting-{viewportName}");
        Assert.Contains(coverage, await page.Page.ContentAsync(), StringComparison.Ordinal);
        Assert.Equal("Any amount owed", await page.Page.Locator("[data-payment-authorization-coverage]").InnerTextAsync());
        Assert.Equal("One time only", await page.Page.Locator("[data-payment-authorization-frequency-words]").InnerTextAsync());
        Assert.Equal(1, await page.Page.Locator("[data-payment-authorization-link-shown]").CountAsync());
        Assert.Equal(1, await page.Page.GetByText("See the signature request").CountAsync());

        await CheckAsync(page, $"Admin/payment-authorizations?Options.Payer={Uri.EscapeDataString(payer.ToString())}", $"Admin-authorizations-{viewportName}");
        Assert.Contains(coverage, await page.Page.ContentAsync(), StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task TheSettings_ShowTheDraftsAndSayToReviewThem(string viewportName)
    {
        // Arrange
        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));

        // Act
        await CheckAsync(page, "Admin/Settings/" + PaymentAuthorizationsConstants.SettingsGroupId, $"Admin-authorization-settings-{viewportName}");

        // Assert
        Assert.Contains("Review every text with your attorney", await page.Page.ContentAsync(), StringComparison.Ordinal);
    }

    // Opens a page, or takes the one that is open, and checks it.
    private static async Task CheckAsync(SitePage page, string path, string name)
    {
        if (path is not null)
        {
            var response = await page.GotoAsync(path);

            Assert.True(response?.Ok, $"{path} answered {response?.Status}.");
        }

        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(name);

        PageAssert.NoFindings(name, page, accessibility, ux, _pickerFocus);
    }

    private Task<PartyRef> GetAdminAsync()
    {
        if (_site.Host is null)
        {
            Assert.Skip("The journey needs the hosted site.");
        }

        return _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var user = Assert.IsType<User>(await services.GetRequiredService<IUserService>().GetUserAsync(TestSiteLogin.UserName));

            return new PartyRef(PartyKinds.User, user.UserId);
        });
    }

    private async Task<PaymentAuthorizationResult> RequestAsync()
    {
        var payer = await GetAdminAsync();

        return await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var result = await services.GetRequiredService<IPaymentAuthorizationService>().RequestAsync(new PaymentAuthorizationCreate
            {
                Payer = payer,
                PayerName = "Contoso",
                Rail = PaymentAuthorizationsConstants.Rails.BankDebit,
                MethodReference = "pm_contoso_checking",
                MethodLabel = "Contoso Bank business checking",
                Last4 = "6789",
                HolderType = BankAccountHolderType.Business,
                Scope = new PaymentAuthorizationScope
                {
                    SourceScope = PaymentAuthorizationSourceScope.Record,
                    Source = new RecordRef("JourneyRecord", Guid.NewGuid().ToString("n")),
                    SourceDescription = LongCoverage,
                    MaxAmount = 1250,
                    Currency = "USD",
                    Frequency = PaymentAuthorizationFrequency.Monthly,
                },
                SignerName = "Pat Payer",
                SignerUserId = payer.Id,
            }, TestContext.Current.CancellationToken);

            Assert.True(result.Succeeded, string.Join(" ", result.Errors));

            return result;
        });
    }
}
