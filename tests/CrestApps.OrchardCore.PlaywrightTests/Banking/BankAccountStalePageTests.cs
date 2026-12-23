using CrestApps.OrchardCore.Banking;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Banking;

/// <summary>
/// Staff have the page of a bank account open while something else changes the account, such as a payment the bank sent back
/// or a correction. What they save then never undoes it, and never verifies what they didn't see.
/// </summary>
public sealed class BankAccountStalePageTests
{
    private const string RoutingNumber = "021000021";
    private const string CorrectedRoutingNumber = "011000015";

    private readonly SiteFixture _site;

    public BankAccountStalePageTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AStatusThatChangedMeanwhile_IsKept_AndAChoiceIsMadeKnowingIt(string viewportName)
    {
        // Arrange
        var id = await AddAccountAsync(BankAccountStatus.Verified);

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));
        var bankName = Field(page, "input", "BankName");
        var reason = Field(page, "input", "StatusReason");
        var status = Field(page, "select", "Status");

        // Act and assert 1: nobody chose a status, so the new one stays.
        await OpenAsync(page, id);
        await ChangeAsync(id, BankAccountStatus.Failed);
        await bankName.FillAsync("Second Bank");
        await SaveAsync(page);
        Assert.DoesNotContain("/edit/", page.Page.Url, StringComparison.Ordinal);

        var account = await ReadAsync(id);

        Assert.Equal((BankAccountStatus.Failed, "Second Bank"), (account.Status, account.BankName));

        // Act and assert 2: a chosen one is refused, with everything typed still there, and saved the second time.
        await OpenAsync(page, id);
        await ChangeAsync(id, BankAccountStatus.Unverified);
        await bankName.FillAsync("Third Bank");
        await reason.FillAsync("Called the bank again");
        await status.SelectOptionAsync(nameof(BankAccountStatus.Verified));
        await SaveAsync(page);
        await CheckRefusedAsync(page, "bank-account-stale-status", "since you opened this page");
        await Expect(status).ToHaveValueAsync(nameof(BankAccountStatus.Verified));
        await Expect(bankName).ToHaveValueAsync("Third Bank");
        await Expect(reason).ToHaveValueAsync("Called the bank again");
        Assert.Equal("Second Bank", (await ReadAsync(id)).BankName);
        await SaveAsync(page);

        account = await ReadAsync(id);

        Assert.Equal((BankAccountStatus.Verified, "Third Bank"), (account.Status, account.BankName));
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AChoiceTheAccountDoesNotAllowAnyMore_FallsBackToTheStatusItHas(string viewportName)
    {
        // Arrange: from Verified it can't go to Verification sent, which the page offered.
        var id = await AddAccountAsync(BankAccountStatus.Unverified);

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));
        var status = Field(page, "select", "Status");

        await OpenAsync(page, id);
        await ChangeAsync(id, BankAccountStatus.Verified);

        // Act
        await status.SelectOptionAsync(nameof(BankAccountStatus.VerificationSent));
        await SaveAsync(page);

        // Assert
        await CheckRefusedAsync(page, "bank-account-stale-choice", "since you opened this page");
        await Expect(status).ToHaveValueAsync(nameof(BankAccountStatus.Verified));
        await SaveAsync(page);
        Assert.Equal(BankAccountStatus.Verified, (await ReadAsync(id)).Status);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task NumbersNobodyChecked_AreNotVerified_AndACorrectionIsNotUndone(string viewportName)
    {
        // Arrange
        var id = await AddAccountAsync(BankAccountStatus.Unverified);

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));
        var routingNumber = Field(page, "input", "RoutingNumber");
        var accountNumber = Field(page, "input", "AccountNumber");
        var status = Field(page, "select", "Status");

        // Act and assert 1: the bank corrects the account while its page is open.
        await OpenAsync(page, id);
        await CorrectAsync(id);
        await status.SelectOptionAsync(nameof(BankAccountStatus.Verified));
        await SaveAsync(page);
        await CheckRefusedAsync(page, "bank-account-stale-numbers", "numbers changed since you opened this page");
        await Expect(status).ToHaveValueAsync(nameof(BankAccountStatus.Unverified));
        await Expect(routingNumber).ToHaveValueAsync(CorrectedRoutingNumber);
        await Expect(page.Page.Locator("body")).ToContainTextAsync("4321");
        await SaveAsync(page);

        var account = await ReadAsync(id);

        Assert.Equal((BankAccountStatus.Unverified, CorrectedRoutingNumber), (account.Status, account.RoutingNumber));

        // Act and assert 2: a new number is not kept on a refused page, so saving again verifies nothing.
        await OpenAsync(page, id);
        await accountNumber.FillAsync("555666777");
        await status.SelectOptionAsync(nameof(BankAccountStatus.Verified));
        await SaveAsync(page);
        await CheckRefusedAsync(page, "bank-account-new-number-refused", "Save the new numbers first");
        await Expect(status).ToHaveValueAsync(nameof(BankAccountStatus.Unverified));
        await Expect(accountNumber).ToHaveValueAsync(string.Empty);
        await Expect(page.Page.Locator("body")).ToContainTextAsync("Enter the account number again");
        Assert.DoesNotContain("555666777", await page.Page.ContentAsync(), StringComparison.Ordinal);
        await Expect(page.Page.Locator("body")).ToContainTextAsync("4321");
        await SaveAsync(page);

        account = await ReadAsync(id);

        Assert.Equal((BankAccountStatus.Unverified, "4321"), (account.Status, BankAccountNumbers.LastDigits(account)));
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task OneNumberTypedForNumbersThatChanged_IsRefused_AndACorrectedAccountTypeStays(string viewportName)
    {
        // Arrange
        var id = await AddAccountAsync(BankAccountStatus.Unverified);

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));
        var accountNumber = Field(page, "input", "AccountNumber");

        // Act and assert 1: the number typed belongs to the routing number the page showed.
        await OpenAsync(page, id);
        await CorrectAsync(id, accountNumber: null, BankAccountKind.Savings);
        await accountNumber.FillAsync("555666777");
        await SaveAsync(page);
        await CheckRefusedAsync(page, "bank-account-stale-pair", "numbers changed since you opened this page");
        await Expect(Field(page, "input", "RoutingNumber")).ToHaveValueAsync(CorrectedRoutingNumber);
        await Expect(Field(page, "select", "Kind")).ToHaveValueAsync(nameof(BankAccountKind.Savings));

        var account = await ReadAsync(id);

        Assert.Equal((CorrectedRoutingNumber, "6789"), (account.RoutingNumber, BankAccountNumbers.LastDigits(account)));

        // Act and assert 2: now the page shows the other one.
        await accountNumber.FillAsync("555666777");
        await SaveAsync(page);

        account = await ReadAsync(id);

        Assert.Equal((CorrectedRoutingNumber, "6777", BankAccountKind.Savings), (account.RoutingNumber, BankAccountNumbers.LastDigits(account), account.Kind));
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task APageRefusedForSomethingElse_NeverPostsAStatusNobodyChose(string viewportName)
    {
        // Arrange: from Verified it can't go to Verification sent, which the page showed.
        var id = await AddAccountAsync(BankAccountStatus.VerificationSent);

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));
        var holderName = Field(page, "input", "HolderName");

        await OpenAsync(page, id);
        await ChangeAsync(id, BankAccountStatus.Verified);

        // Act and assert
        await holderName.FillAsync(string.Empty);
        await SaveAsync(page);
        Assert.Contains("/edit/", page.Page.Url, StringComparison.Ordinal);
        await Expect(Field(page, "select", "Status")).ToHaveValueAsync(nameof(BankAccountStatus.Verified));
        await holderName.FillAsync("Pat Doe");
        await SaveAsync(page);
        Assert.DoesNotContain("/edit/", page.Page.Url, StringComparison.Ordinal);
        Assert.Equal(BankAccountStatus.Verified, (await ReadAsync(id)).Status);
    }

    private static ILocatorAssertions Expect(ILocator locator)
        => Assertions.Expect(locator);

    private static ILocator Field(SitePage page, string element, string name)
        => page.Page.Locator($"{element}[name$='.{name}']");

    private static async Task OpenAsync(SitePage page, string id)
    {
        var response = await page.GotoAsync("Admin/banking/accounts/edit/" + id);

        Assert.True(response?.Ok, $"The page of the account answered {response?.Status}.");
    }

    private static async Task CheckRefusedAsync(SitePage page, string name, string message)
    {
        Assert.Contains("/edit/", page.Page.Url, StringComparison.Ordinal);
        await Expect(page.Page.GetByText(message).First).ToBeVisibleAsync();

        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(name);

        // The close button of a notification is Orchard Core's.
        PageAssert.NoFindings(name, page, accessibility, ux, ["target-size: button.btn-close"]);
    }

    // Waits until the next page is there: the one before may be idle already.
    private static async Task SaveAsync(SitePage page)
    {
        await page.Page.EvaluateAsync("() => { window.leaving = true; }");
        await page.Page.Locator(".action-bar-bottom button[type='submit']").First.ClickAsync();
        await page.Page.WaitForFunctionAsync("() => !window.leaving && document.readyState === 'complete'");
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    private async Task<string> AddAccountAsync(BankAccountStatus status)
    {
        if (_site.Host is null)
        {
            Assert.Skip("The test seeds its bank account in the hosted site.");
        }

        await _site.Host.EnableFeaturesAsync(ShellSettings.DefaultShellName, BankingConstants.Features.Banking);

        return await InSiteAsync(async services =>
        {
            var manager = services.GetRequiredService<IBankAccountManager>();
            var service = services.GetRequiredService<IBankAccountService>();
            var account = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            account.Name = "Stale page " + Guid.NewGuid().ToString("N")[..8];
            account.HolderName = "Pat Doe";
            account.BankName = "First Bank";

            Assert.Empty(service.ApplyNumbers(account, RoutingNumber, "123456789"));
            await manager.CreateAsync(account, TestContext.Current.CancellationToken);

            if (status != BankAccountStatus.Unverified)
            {
                Assert.True(await service.ChangeStatusAsync(account, status, "Called the bank", cancellationToken: TestContext.Current.CancellationToken));
            }

            return account.ItemId;
        });
    }

    private async Task ChangeAsync(string id, BankAccountStatus status)
        => Assert.True(await InSiteAsync(async services => await services.GetRequiredService<IBankAccountService>().ChangeStatusAsync(
            await FindAsync(services, id),
            status,
            "Changed meanwhile",
            cancellationToken: TestContext.Current.CancellationToken)));

    private async Task CorrectAsync(string id, string accountNumber = "987654321", BankAccountKind? kind = null)
    {
        // The page tells numbers apart by the second they changed in.
        await Task.Delay(TimeSpan.FromSeconds(1.1), TestContext.Current.CancellationToken);
        await InSiteAsync(async services =>
        {
            var account = await FindAsync(services, id);

            Assert.Empty(services.GetRequiredService<IBankAccountService>().ApplyCorrection(account, CorrectedRoutingNumber, accountNumber, kind));
            await services.GetRequiredService<IBankAccountManager>().UpdateAsync(account, cancellationToken: TestContext.Current.CancellationToken);

            return true;
        });
    }

    private Task<BankAccount> ReadAsync(string id)
        => InSiteAsync(services => FindAsync(services, id));

    private static async Task<BankAccount> FindAsync(IServiceProvider services, string id)
        => await services.GetRequiredService<IBankAccountManager>().FindByIdAsync(id, TestContext.Current.CancellationToken);

    private Task<T> InSiteAsync<T>(Func<IServiceProvider, Task<T>> operation)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, operation);
}
