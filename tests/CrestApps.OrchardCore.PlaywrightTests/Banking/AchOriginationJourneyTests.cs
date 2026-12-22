using System.Text;
using CrestApps.OrchardCore.Ach.Models;
using CrestApps.OrchardCore.Ach.Services;
using CrestApps.OrchardCore.Banking;
using CrestApps.OrchardCore.Banking.AchOrigination;
using CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Tests.AchOrigination;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.PlaywrightTests.Banking;

/// <summary>
/// ACH Origination from end to end, at desktop and phone width: an originator is set up, a direct deposit batch becomes
/// a bank file, the file is downloaded and marked sent, the bank's file of returns is uploaded, a notice of change is
/// applied, and the return rates report is opened.
/// </summary>
public sealed class AchOriginationJourneyTests
{
    private const string RoutingNumber = "021000021";

    // The close button of Orchard Core's message, shown after an action.
    private static readonly string[] _message = ["target-size: button.btn-close.btn-close-white:"];

    private readonly SiteFixture _site;

    public AchOriginationJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports
        => new(Viewport.All.Select(viewport => viewport.Name));

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AFile_IsMadeSentReturnedAndCorrected(string viewportName)
    {
        // Arrange: two payees and their open batch; the originator is added on the page.
        var seeded = await SeedAsync(viewportName);
        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));

        // The bank account points to its originator, which it does not have yet.
        await OpenAsync(page, $"Admin/banking/accounts/edit/{seeded.OriginId}");
        await Assertions.Expect(page.Page.GetByText("No ACH originator sends files from this account")).ToBeVisibleAsync();
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Add ACH originator" }).ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Assertions.Expect(page.Page.Locator("select[name$='BankAccountId']")).ToHaveValueAsync(seeded.OriginId);
        await CheckAsync(page, "ach-originator-create");

        // Saving without the bank's values says what is missing, next to each field.
        await SubmitAsync(page, isNewPage: false);
        await Assertions.Expect(page.Page.Locator(".field-validation-error").First).ToBeVisibleAsync();
        await CheckAsync(page, "ach-originator-invalid");
        await FillAsync(page, "Name", "Contoso payroll " + viewportName);
        await FillAsync(page, "CompanyName", "CONTOSO LTD");
        await FillAsync(page, "CompanyIdentification", "1123456789");
        await FillAsync(page, "ImmediateOrigin", "1123456789");
        await FillAsync(page, "ImmediateOriginName", "CONTOSO LTD");
        await FillAsync(page, "CompanyEntryDescription", "PAYROLL");
        await FillAsync(page, "MaxDayCredits", "50000.00");
        await SubmitAsync(page);
        await Assertions.Expect(page.Page.GetByText("Contoso payroll " + viewportName).First).ToBeVisibleAsync();
        await CheckAsync(page, "ach-originators", _message);
        await OpenAsync(page, "Admin/banking/ach-originators");
        await page.Page.GetByRole(AriaRole.Link, new() { Name = "Contoso payroll " + viewportName }).First.ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Assertions.Expect(page.Page.Locator("input[name$='MaxDayCredits']")).ToHaveValueAsync(new System.Text.RegularExpressions.Regex("^50000(\\.00)?$"));
        await CheckAsync(page, "ach-originator-edit");

        // The batch is released, which makes its file.
        await OpenAsync(page, "Admin/banking/disbursement-batches");
        await ActAsync(page, $"a[href*='disbursement-batches/release/{seeded.BatchId}']", confirm: true);
        var file = await FileOfAsync(seeded.BatchId);
        await OpenAsync(page, $"Admin/banking/ach-files?ProfileId={file.File.ProfileId}");
        await Assertions.Expect(page.Page.GetByText(file.File.FileName).First).ToBeVisibleAsync();
        await CheckAsync(page, "ach-files", ["focus-visible: button \"Contoso payroll", "focus-visible: button \"All statuses\":"]);
        await page.Page.Locator($"a[href*='ach-files/details/{file.File.ItemId}']").First.ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Assertions.Expect(page.Page.GetByText("Not sent").First).ToBeVisibleAsync();
        Assert.DoesNotContain(seeded.FirstNumber, await page.Page.ContentAsync(), StringComparison.Ordinal);
        await CheckAsync(page, "ach-file");

        // While something sends the file, nobody can let it be sent again. A send that stopped half way says so and waits for
        // a person, who can.
        await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, services => services.GetRequiredService<IAchFileService>().ClaimAsync(file.File.ItemId, "Nightly bank upload"));
        await OpenAsync(page, $"Admin/banking/ach-files/details/{file.File.ItemId}");
        await Assertions.Expect(page.Page.GetByText("Being sent").First).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.Locator($"a[href*='ach-files/reopen/{file.File.ItemId}']")).ToHaveCountAsync(0);
        await CheckAsync(page, "ach-file-being-sent");
        await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var store = services.GetRequiredService<IAchOriginatedFileStore>();
            var claimed = await store.FindByIdAsync(file.File.ItemId);

            claimed.TransmissionStartedUtc = claimed.TransmissionStartedUtc.Value.AddHours(-1);
            await store.UpdateAsync(claimed);
        });
        await OpenAsync(page, $"Admin/banking/ach-files/details/{file.File.ItemId}");
        await Assertions.Expect(page.Page.GetByText("Nightly bank upload started to send it")).ToBeVisibleAsync();
        await CheckAsync(page, "ach-file-interrupted");
        await ActAsync(page, $"a[href*='ach-files/reopen/{file.File.ItemId}']", confirm: true);
        await Assertions.Expect(page.Page.Locator($"a[href*='ach-files/reopen/{file.File.ItemId}']")).ToHaveCountAsync(0);
        await OpenAsync(page, $"Admin/banking/ach-files/details/{file.File.ItemId}");

        // Downloaded, it is a file the bank can read, and the site waits for a person to say whether it was uploaded; marked
        // sent, it says so.
        var text = await DownloadAsync(page, file.File.ItemId);
        var read = new AchFileReader().Read(text);
        Assert.Empty(read.Problems);
        Assert.Equal(file.Entries.Select(entry => entry.TraceNumber), read.File.Batches.Single().Entries.Select(entry => entry.TraceNumber));
        await OpenAsync(page, $"Admin/banking/ach-files/details/{file.File.ItemId}");
        await Assertions.Expect(page.Page.Locator($"a[href*='ach-files/not-uploaded/{file.File.ItemId}']")).ToHaveCountAsync(1);
        await CheckAsync(page, "ach-file-downloaded");
        await ActAsync(page, $"a[href*='ach-files/mark-sent/{file.File.ItemId}']", confirm: true);
        await Assertions.Expect(page.Page.Locator(".badge", new() { HasText = "Sent" }).First).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.Locator($"a[href*='ach-files/mark-sent/{file.File.ItemId}']")).ToHaveCountAsync(0);
        await CheckAsync(page, "ach-file-sent", _message);
        await OpenAsync(page, $"Admin/banking/ach-files/reject/{file.File.ItemId}");
        await CheckAsync(page, "ach-file-reject");

        // A sent file is rejected only once the bank said that it did not process it.
        await page.Page.Locator("textarea[name$='Reason']").FillAsync("Wrong company id");
        await SubmitAsync(page);
        await Assertions.Expect(page.Page.Locator(".field-validation-error").Filter(new() { HasText = "Ask the bank first" })).ToBeVisibleAsync();
        await CheckAsync(page, "ach-file-reject-unconfirmed");

        // The bank's file: the first payment came back, the second payee's account has another number, a contested return is
        // for a person, and so are two returns of the second payment with other amounts.
        await OpenAsync(page, "Admin/banking/ach-returns/import");
        await CheckAsync(page, "ach-returns-import");
        await page.Page.Locator("input[type='file']").SetInputFilesAsync(new FilePayload
        {
            Name = "returns.ach",
            MimeType = "text/plain",
            Buffer = Encoding.ASCII.GetBytes(AchReturnFiles.Build(
                AchReturnFiles.Return(file.Entries[0], "R03"),
                AchReturnFiles.Notice(file.Entries[1], "C01", "987654321"),
                AchReturnFiles.Return(file.Entries[0], "R73"),
                AchReturnFiles.Return(file.Entries[1], "R01") with { AmountCents = 100 },
                AchReturnFiles.Return(file.Entries[1], "R02") with { AmountCents = 200 })),
        });
        await SubmitAsync(page);
        await Assertions.Expect(page.Page.GetByText("1 payment marked returned.")).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.GetByText("1 notice of change waits to be applied.")).ToBeVisibleAsync();
        await CheckAsync(page, "ach-returns-imported");

        // The notice is applied, and the contested return recorded as reviewed.
        await OpenAsync(page, $"Admin/banking/ach-returns?FileId={file.File.ItemId}");
        await CheckAsync(page, "ach-returns", ["focus-visible: button \"All kinds\":", "focus-visible: button \"All statuses\":"]);
        await ActAsync(page, "a[href*='ach-returns/apply/']", confirm: true);
        await Assertions.Expect(page.Page.Locator("a[href*='ach-returns/apply/']")).ToHaveCountAsync(0);
        Assert.Equal("987654321", await NumberOfAsync(seeded.SecondPayeeId));
        await OpenAsync(page, $"Admin/banking/ach-returns?FileId={file.File.ItemId}");
        await ActAsync(page, $"a[href*='ach-returns/review/{await ReturnIdAsync(file.Entries[0], "R73")}']", confirm: false);
        await Assertions.Expect(page.Page.Locator("input[name$='NotReturned']")).ToHaveCountAsync(0);
        await page.Page.Locator("textarea[name$='Note']").FillAsync("The bank keeps the return.");
        await CheckAsync(page, "ach-return-review");
        await SubmitAsync(page);
        await Assertions.Expect(page.Page.Locator(".badge", new() { HasText = "Reviewed" }).First).ToBeVisibleAsync();

        // The bank says that one of the two returns with another amount is not about the payment: a person says so, and only
        // with the payment ticked.
        await OpenAsync(page, $"Admin/banking/ach-returns/review/{await ReturnIdAsync(file.Entries[1], "R02")}");
        await page.Page.Locator("textarea[name$='Note']").FillAsync("The bank has another payment with this number.");
        await CheckAsync(page, "ach-return-not-returned");
        await SubmitAsync(page);
        await Assertions.Expect(page.Page.Locator(".field-validation-error").Filter(new() { HasText = "Tick the payment" })).ToBeVisibleAsync();
        await page.Page.Locator("input[name$='NotReturned']").CheckAsync();
        await SubmitAsync(page);
        await Assertions.Expect(page.Page.GetByText("The payment is recorded as not returned.")).ToBeVisibleAsync();

        // The other one is: a person says which payment it is about, after a question.
        var returned = await ReturnIdAsync(file.Entries[1], "R01");
        await OpenAsync(page, $"Admin/banking/ach-returns?Search={file.Entries[1].TraceNumber}");
        await ActAsync(page, $"a[href*='ach-returns/apply-to-payment/{returned}']", confirm: false);
        await Assertions.Expect(page.Page.GetByText("The bank names another amount than the payment's.")).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.Locator("input[name$='OwnerId']")).ToBeCheckedAsync();
        await CheckAsync(page, "ach-return-apply-to-payment");
        await LeaveAsync(page, async () =>
        {
            await page.Page.Locator(".action-bar-bottom button[type='submit']").First.ClickAsync();
            await page.Page.Locator(".modal.show #modalOkButton").ClickAsync();
        });
        await Assertions.Expect(page.Page.GetByText("The payment is marked returned.")).ToBeVisibleAsync();

        // The rates of the originator, and the settings.
        await OpenAsync(page, "Admin/Reports/view/ach-return-rates");
        await Assertions.Expect(page.Page.GetByText("Contoso payroll " + viewportName).First).ToBeVisibleAsync();
        await CheckAsync(page, "ach-return-rates");
        await OpenAsync(page, "Admin/Settings/banking");
        await Assertions.Expect(page.Page.Locator("input[name$='SameDayEntryLimit']")).ToBeVisibleAsync();
        await CheckAsync(page, "ach-settings");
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

    private static async Task<string> DownloadAsync(SitePage page, string fileId)
    {
        var link = await RevealAsync(page, $"a[href*='ach-files/download/{fileId}']");
        var download = await page.Page.RunAndWaitForDownloadAsync(() => link.ClickAsync());
        var path = await download.PathAsync();

        // The browser records the link's request as aborted when it turns into a download; nothing else may go wrong.
        Assert.All(page.Problems, problem => Assert.Contains($"ach-files/download/{fileId}: net::ERR_ABORTED", problem, StringComparison.Ordinal));
        page.ClearProblems();

        return await File.ReadAllTextAsync(path, Encoding.ASCII);
    }

    private Task<(AchOriginatedFile File, List<AchOriginatedEntry> Entries)> FileOfAsync(string batchId)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var file = await services.GetRequiredService<IAchFileService>().FindByGroupAsync(DisbursementsConstants.AchOwnerKind, batchId);

            Assert.NotNull(file);

            var entries = await services.GetRequiredService<CrestApps.OrchardCore.Banking.AchOrigination.Core.Services.IAchOriginatedEntryStore>().ListByFileAsync(file.ItemId);

            return (file, entries.OrderBy(entry => entry.TraceNumber, StringComparer.Ordinal).ToList());
        });

    private Task<string> ReturnIdAsync(AchOriginatedEntry entry, string code)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
            (await services.GetRequiredService<IAchReturnItemStore>().ListByTraceNumbersAsync([entry.TraceNumber])).Single(item => item.Code == code).ItemId);

    private Task<string> NumberOfAsync(string accountId)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var account = await services.GetRequiredService<IBankAccountManager>().FindByIdAsync(accountId);

            return await services.GetRequiredService<IBankAccountService>().RevealAccountNumberAsync(account, "journey");
        });

    private async Task<Seeded> SeedAsync(string key)
    {
        if (_site.Host is null)
        {
            Assert.Skip("The journey seeds its batch on the hosted site.");
        }

        await _site.Host.EnableFeaturesAsync(
            ShellSettings.DefaultShellName,
            BankingConstants.Features.Banking,
            DisbursementsConstants.Features.Disbursements,
            AchOriginationConstants.Features.AchOrigination,
            DisbursementsConstants.Features.DirectDeposit,
            CrestApps.OrchardCore.Reports.ReportsConstants.Feature);

        return await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var manager = services.GetRequiredService<IBankAccountManager>();
            var bankAccounts = services.GetRequiredService<IBankAccountService>();
            var disbursements = services.GetRequiredService<IDisbursementService>();
            var today = DateOnly.FromDateTime((await services.GetRequiredService<ILocalClock>().GetLocalNowAsync()).DateTime);
            var arrival = services.GetRequiredService<IBankingCalendar>().NextBusinessDay(today);

            async Task<BankAccount> AccountAsync(string name, string number, PartyRef owner)
            {
                var account = await manager.NewAsync();

                account.Name = name;
                account.HolderName = owner.IsEmpty ? "Contoso Ltd" : "Pat Doe";
                account.Owner = owner;
                account.BankName = "First Bank";
                Assert.Empty(bankAccounts.ApplyNumbers(account, RoutingNumber, number));
                await manager.CreateAsync(account);

                return account;
            }

            var origin = await AccountAsync("Payroll account " + key, "900444555", default);
            var ids = new List<string>();
            var payees = new List<string>();

            foreach (var (staffId, name, number, amount) in new[] { ("pat", "Pat Doe", "123456789", 1250.50m), ("lee", "Lee Park", "555000111", 980.07m) })
            {
                var payee = await AccountAsync("Pay account", number, new PartyRef("Staff", staffId + key));

                Assert.True(await bankAccounts.ChangeStatusAsync(payee, BankAccountStatus.Verified, "Called the bank"));

                var result = await disbursements.CreateAsync(new DisbursementRequest
                {
                    Payee = payee.Owner,
                    PayeeName = name,
                    Amount = amount,
                    Method = DisbursementsConstants.Methods.Ach,
                    SourceBankAccountId = origin.ItemId,
                    DestinationBankAccountId = payee.ItemId,
                    IdempotencyKey = $"ach-journey-{key}-{staffId}",
                });

                Assert.True(result.Succeeded, string.Join(" ", result.Errors));
                ids.Add(result.Disbursement.ItemId);
                payees.Add(payee.ItemId);
            }

            var (batch, problems) = await disbursements.CreateBatchAsync(DisbursementsConstants.Providers.Nacha, ids, arrival);

            Assert.Empty(problems);

            return new Seeded(origin.ItemId, batch.ItemId, payees[1], "123456789");
        });
    }

    private sealed record Seeded(string OriginId, string BatchId, string SecondPayeeId, string FirstNumber);
}
