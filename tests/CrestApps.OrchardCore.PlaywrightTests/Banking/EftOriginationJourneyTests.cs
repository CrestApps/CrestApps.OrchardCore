using System.Text;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Banking;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Banking.EftOrigination;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.PlaywrightTests.Banking;

/// <summary>
/// EFT Origination from end to end, at desktop and phone width: an EFT originator is set up and makes a test file, its next
/// file number is corrected, a batch becomes a bank file, is downloaded and marked sent, the bank returns a payment, and it
/// refuses a file.
/// </summary>
public sealed class EftOriginationJourneyTests
{
    private const string RoutingNumber = "12345-001";

    private readonly SiteFixture _site;

    public EftOriginationJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports
        => new(Viewport.All.Select(viewport => viewport.Name));

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AnEftFile_IsMadeDownloadedSentReturnedAndRefused(string viewportName)
    {
        // Arrange
        var seeded = await SeedAsync(viewportName);
        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));

        // Saving the originator without the bank's values says what is missing, next to each field.
        await OpenAsync(page, "Admin/banking/eft-originators/create");
        await CheckAsync(page, "eft-originator-create");
        await SubmitAsync(page, isNewPage: false);
        await Assertions.Expect(page.Page.Locator(".field-validation-error").First).ToBeVisibleAsync();
        await CheckAsync(page, "eft-originator-invalid");
        await page.Page.Locator("select[name$='BankAccountId']").SelectOptionAsync(seeded.OriginId);
        await FillAsync(page, "Name", "Contoso EFT " + viewportName);
        await FillAsync(page, "OriginatorId", "CONTOSO001");
        await FillAsync(page, "DestinationDataCentre", "00610");
        await FillAsync(page, "ShortName", "CONTOSO");
        await FillAsync(page, "LongName", "Contoso Ltd");
        await FillAsync(page, "MaxFileCredits", "50000.00");
        await SubmitAsync(page);
        await OpenAsync(page, "Admin/banking/eft-originators");
        await CheckAsync(page, "eft-originators");
        await page.Page.GetByRole(AriaRole.Link, new() { Name = "Contoso EFT " + viewportName }).First.ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Assertions.Expect(page.Page.Locator("input[name$='OriginatorId']")).ToHaveValueAsync("CONTOSO001");
        await CheckAsync(page, "eft-originator-edit");
        var originatorId = new Uri(page.Page.Url).Segments.Last();

        // A test file takes no number, and the next number can be corrected.
        await OpenAsync(page, "Admin/banking/eft-originators");
        var test = (await DownloadAsync(page, $"a[href*='eft-originators/test-file/{originatorId}']", $"eft-originators/test-file/{originatorId}")).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, test.Length);
        await OpenAsync(page, "Admin/banking/eft-originators");
        await ActAsync(page, $"a[href*='eft-originators/file-number/{originatorId}']", confirm: false);
        await CheckAsync(page, "eft-file-number");
        await FillAsync(page, "NextNumber", "0");
        await page.Page.Locator("input[name='NextNumber']").EvaluateAsync("input => input.removeAttribute('min')");
        await SubmitAsync(page, isNewPage: false);
        await Assertions.Expect(page.Page.Locator(".field-validation-error").First).ToBeVisibleAsync();
        await FillAsync(page, "NextNumber", "1");
        await SubmitAsync(page);

        // The account it sends from says so, and has no card for American files.
        await OpenAsync(page, $"Admin/banking/accounts/edit/{seeded.OriginId}");
        await Assertions.Expect(page.Page.GetByText("Bank files (EFT)")).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.GetByText("Bank files (ACH)")).ToHaveCountAsync(0);
        await Assertions.Expect(page.Page.GetByText("Institution 001, transit 12345")).ToBeVisibleAsync();
        await CheckAsync(page, "eft-bank-account");

        // Released, the batch has its file, which is the Canadian format and holds both payments.
        await OpenAsync(page, "Admin/banking/disbursement-batches");
        await ActAsync(page, $"a[href*='disbursement-batches/release/{seeded.PaidBatchId}']", confirm: true);
        await CheckAsync(page, "eft-batches");
        var lines = (await DownloadAsync(page, $"a[href*='disbursement-batches/download/{seeded.PaidBatchId}']", $"disbursement-batches/download/{seeded.PaidBatchId}")).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, lines.Length);
        Assert.All(lines, line => Assert.Equal(1464, line.Length));
        Assert.StartsWith("A000000001CONTOSO001", lines[0], StringComparison.Ordinal);
        Assert.Contains("1234567", lines[1], StringComparison.Ordinal);
        Assert.Contains("7770001", lines[1], StringComparison.Ordinal);

        // Taken, the file asks before it is given out again. Sent, the batch can be marked paid.
        await OpenAsync(page, "Admin/banking/disbursement-batches");
        await Assertions.Expect(page.Page.Locator($"a[href*='disbursement-batches/download/{seeded.PaidBatchId}'][data-message]")).ToHaveCountAsync(1);
        await ActAsync(page, $"a[href*='disbursement-batches/settle/{seeded.PaidBatchId}']", confirm: true);
        await Assertions.Expect(page.Page.GetByText("is not recorded as sent")).ToBeVisibleAsync();
        await ActAsync(page, $"a[href*='disbursement-batches/sent/{seeded.PaidBatchId}']", confirm: true);
        await Assertions.Expect(page.Page.GetByText("The bank file is recorded as sent.")).ToBeVisibleAsync();

        // The bank returned one of them: what it said is recorded.
        await OpenAsync(page, $"Admin/banking/disbursements?BatchId={seeded.PaidBatchId}");
        await CheckAsync(page, "eft-disbursements");
        await ActAsync(page, $"a[href*='disbursements/return/{seeded.ReturnedId}']", confirm: false);
        await CheckAsync(page, "eft-return");
        await FillAsync(page, "Code", "905");
        await page.Page.Locator("textarea[name='Reason']").FillAsync("Account closed");
        await SubmitAsync(page);
        await Assertions.Expect(page.Page.GetByText("is recorded as returned")).ToBeVisibleAsync();
        Assert.Equal(DisbursementStatus.Returned, await StatusOfAsync(seeded.ReturnedId));

        // The bank refused another file: nobody in it is paid.
        await OpenAsync(page, "Admin/banking/disbursement-batches");
        await ActAsync(page, $"a[href*='disbursement-batches/release/{seeded.RefusedBatchId}']", confirm: true);
        await ActAsync(page, $"a[href*='disbursement-batches/reject/{seeded.RefusedBatchId}']", confirm: true);
        await Assertions.Expect(page.Page.GetByText("The batch is recorded as refused by the bank.")).ToBeVisibleAsync();
        await CheckAsync(page, "eft-batch-refused");
        Assert.Equal(DisbursementStatus.Failed, await StatusOfAsync(seeded.RefusedId));
    }

    private static async Task OpenAsync(SitePage page, string path)
    {
        var response = await page.GotoAsync(path);

        Assert.True(response?.Ok, $"{path} answered {response?.Status}.");
    }

    private static Task FillAsync(SitePage page, string name, string value)
        => page.Page.Locator($"input[name$='.{name}'], input[name='{name}']").First.FillAsync(value);

    private static async Task SubmitAsync(SitePage page, bool isNewPage = true)
    {
        var button = page.Page.Locator(".action-bar-bottom button[type='submit']").First;

        if (isNewPage)
        {
            await LeaveAsync(page, () => button.ClickAsync());

            return;
        }

        await button.ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    // Clicks a link, opening the menu it is in first, and answers the confirmation.
    private static async Task ActAsync(SitePage page, string selector, bool confirm)
    {
        var link = await RevealAsync(page, selector);

        await LeaveAsync(page, async () =>
        {
            await link.ClickAsync();

            if (confirm)
            {
                await page.Page.Locator(".modal.show #modalOkButton").ClickAsync();
            }
        });
    }

    // Does what opens another page, and waits until that page is there: the one before may be idle already.
    private static async Task LeaveAsync(SitePage page, Func<Task> act)
    {
        await page.Page.EvaluateAsync("() => { window.leaving = true; }");
        await act();
        await page.Page.WaitForFunctionAsync("() => !window.leaving && document.readyState === 'complete'");
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    private static async Task<ILocator> RevealAsync(SitePage page, string selector)
    {
        var link = page.Page.Locator(selector).First;

        if (!await link.IsVisibleAsync())
        {
            var menu = page.Page.Locator(".dropdown, .btn-group, .dropup").Filter(new() { Has = page.Page.Locator(selector) }).Last;

            await menu.Locator("[data-bs-toggle='dropdown']").First.ClickAsync();
        }

        return link;
    }

    private static async Task CheckAsync(SitePage page, string name, IEnumerable<string> upstream = null)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();

        await page.ScreenshotAsync(name);

        // Against the width of the screen: a phone's window grows with a page that is too wide.
        var width = await page.Page.EvaluateAsync<int>("Math.max(document.documentElement.scrollWidth, document.body.scrollWidth)");

        Assert.True(width <= page.Viewport.Width, $"{name} ({page.Viewport}): the page is {width} pixels wide.");
        PageAssert.NoFindings(name, page, accessibility, ux, upstream);
    }

    private static async Task<string> DownloadAsync(SitePage page, string selector, string route)
    {
        var link = await RevealAsync(page, selector);
        var download = await page.Page.RunAndWaitForDownloadAsync(() => link.ClickAsync());
        var path = await download.PathAsync();

        // The browser records the link's request as aborted when it turns into a download; nothing else may go wrong.
        Assert.All(page.Problems, problem => Assert.Matches(Regex.Escape(route) + ".*net::ERR_ABORTED", problem));
        page.ClearProblems();

        return await File.ReadAllTextAsync(path, Encoding.ASCII);
    }

    private Task<DisbursementStatus> StatusOfAsync(string disbursementId)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
            (await services.GetRequiredService<IDisbursementManager>().FindByIdAsync(disbursementId)).Status);

    private async Task<Seeded> SeedAsync(string key)
    {
        if (_site.Host is null)
        {
            Assert.Skip("The journey seeds its batches on the hosted site.");
        }

        await _site.Host.EnableFeaturesAsync(
            ShellSettings.DefaultShellName,
            BankingConstants.Features.Banking,
            DisbursementsConstants.Features.Disbursements,
            EftOriginationConstants.Features.EftOrigination);

        return await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var manager = services.GetRequiredService<IBankAccountManager>();
            var bankAccounts = services.GetRequiredService<IBankAccountService>();
            var disbursements = services.GetRequiredService<IDisbursementService>();
            var today = DateOnly.FromDateTime((await services.GetRequiredService<ILocalClock>().GetLocalNowAsync()).DateTime);

            async Task<BankAccount> AccountAsync(string name, string number, PartyRef owner)
            {
                var account = await manager.NewAsync();

                account.Name = name;
                account.HolderName = owner.IsEmpty ? "Contoso Ltd" : "Pat Doe";
                account.Owner = owner;
                account.BankName = "First Bank";
                account.Country = "CA";
                account.Currency = "CAD";
                Assert.Empty(bankAccounts.ApplyNumbers(account, RoutingNumber, number));
                await manager.CreateAsync(account);

                return account;
            }

            var origin = await AccountAsync("Canadian payroll " + key, "7654321", default);
            var ids = new List<string>();

            foreach (var (staffId, name, number, amount) in new[] { ("pat", "Pat Doe", "1234567", 1250.50m), ("lee", "Lee Park", "7770001", 980.07m), ("sam", "Sam Roy", "8880002", 410.00m) })
            {
                var payee = await AccountAsync("Pay account", number, new PartyRef("Staff", "eft-" + staffId + key));

                Assert.True(await bankAccounts.ChangeStatusAsync(payee, BankAccountStatus.Verified, "Void cheque"));

                var result = await disbursements.CreateAsync(new DisbursementRequest
                {
                    Payee = payee.Owner,
                    PayeeName = name,
                    Amount = amount,
                    Currency = "CAD",
                    Method = DisbursementsConstants.Methods.Eft,
                    SourceBankAccountId = origin.ItemId,
                    DestinationBankAccountId = payee.ItemId,
                    IdempotencyKey = $"eft-journey-{key}-{staffId}",
                });

                Assert.True(result.Succeeded, string.Join(" ", result.Errors));
                ids.Add(result.Disbursement.ItemId);
            }

            var (paid, problems) = await disbursements.CreateBatchAsync(DisbursementsConstants.Providers.Eft, [ids[0], ids[1]], today.AddDays(3));
            var (refused, others) = await disbursements.CreateBatchAsync(DisbursementsConstants.Providers.Eft, [ids[2]], today.AddDays(3));

            Assert.Empty(problems);
            Assert.Empty(others);

            return new Seeded(origin.ItemId, paid.ItemId, refused.ItemId, ids[1], ids[2]);
        });
    }

    private sealed record Seeded(string OriginId, string PaidBatchId, string RefusedBatchId, string ReturnedId, string RefusedId);
}
