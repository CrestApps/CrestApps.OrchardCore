using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Ach.Services;
using CrestApps.OrchardCore.Banking;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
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
/// The Direct Deposit batch screens after the Nacha code moved to the ACH library: the batch list, a released batch's
/// disbursements, the bank file downloaded from the batch's actions and read back as a valid Nacha file, and a return
/// file imported, at desktop and phone width.
/// </summary>
public sealed class DirectDepositBatchJourneyTests
{
    private const string RoutingNumber = "021000021";

    private static readonly SemaphoreSlim _seedLock = new(1, 1);

    private readonly SiteFixture _site;

    public DirectDepositBatchJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports
        => new(Viewport.All.Select(viewport => viewport.Name));

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task DirectDepositBatches_ListShowDownloadAndImportReturns(string viewportName)
    {
        // Arrange
        var batches = await SeedAsync(viewportName);
        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));

        // Act + Assert: the batch list, with a released and an open batch.
        var response = await page.GotoAsync("Admin/banking/disbursement-batches");
        Assert.True(response?.Ok, $"The batch list answered {response?.Status}.");
        Assert.True(await page.Page.GetByText("Payroll funding").CountAsync() >= 2, "The batch list shows the batches of the funding account.");
        // Nobody signed in released the seeded batch, so its line names no one.
        await Assertions.Expect(RowOf(page, DownloadLink(page, batches.ReleasedId)).Locator(".admin-list-secondary").Filter(new() { HasText = "released" })).Not.ToContainTextAsync(new Regex("\\bby\\b"));
        await CheckAsync(page, "banking-disbursement-batches");

        // The bank file, downloaded from the released batch's actions.
        var file = await DownloadAsync(page, batches.ReleasedId);
        var read = new AchFileReader().Read(file);
        Assert.Empty(read.Problems);
        Assert.Equal(2, read.File.Batches.Single().Entries.Count);
        Assert.Equal(223057L, read.File.Batches.Single().Entries.Sum(entry => entry.AmountCents));
        Assert.All(file.Split("\r\n", StringSplitOptions.RemoveEmptyEntries), line => Assert.Equal(94, line.Length));

        // The released batch's disbursements, each with its trace number.
        response = await page.GotoAsync($"Admin/banking/disbursements?BatchId={batches.ReleasedId}");
        Assert.True(response?.Ok, $"The batch's disbursements answered {response?.Status}.");
        var traceNumbers = read.File.Batches.Single().Entries.Select(entry => entry.TraceNumber).ToList();
        foreach (var traceNumber in traceNumbers)
        {
            await Assertions.Expect(page.Page.GetByText(traceNumber, new() { Exact = false })).ToBeVisibleAsync();
        }

        await CheckAsync(page, "banking-disbursement-batch");

        // A return file with a return of the first entry and a dishonored return of the second, imported on the returns page.
        response = await page.GotoAsync("Admin/banking/disbursement-batches/returns");
        Assert.True(response?.Ok, $"The returns page answered {response?.Status}.");
        await CheckAsync(page, "banking-disbursement-returns");
        await ImportAsync(page, file);

        // The first entry is returned. The dishonored return changes nothing and is the only problem of the complete file.
        await Assertions.Expect(page.Page.Locator(".alert").First).ToContainTextAsync("1 disbursement marked returned. 0 bank accounts corrected.");
        await Assertions.Expect(page.Page.Locator(".alert li")).ToHaveTextAsync([new Regex($"R61 for trace number {traceNumbers[1]} needs a person: A dishonored return")]);
        await CheckAsync(page, "banking-disbursement-returns-imported");

        // Imported again, both lines are known already, and the page says so.
        await page.GotoAsync("Admin/banking/disbursement-batches/returns");
        await ImportAsync(page, file);
        await Assertions.Expect(page.Page.Locator(".alert").First).ToContainTextAsync("0 disbursements marked returned. 0 bank accounts corrected.");
        await Assertions.Expect(page.Page.Locator(".alert li")).ToHaveTextAsync([new Regex("2 lines of the file were imported before")]);
    }

    private static async Task ImportAsync(SitePage page, string file)
    {
        await page.Page.Locator("input[type='file']").SetInputFilesAsync(new FilePayload
        {
            Name = "returns.ach",
            MimeType = "text/plain",
            Buffer = Encoding.ASCII.GetBytes(ReturnFile(file)),
        });
        await page.Page.Locator(".action-bar-bottom button[type='submit']").ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    private static async Task CheckAsync(SitePage page, string name)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();

        await page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, page, accessibility, ux);
    }

    private static ILocator DownloadLink(SitePage page, string batchId)
        => page.Page.Locator($"a[href*='disbursement-batches/download/{batchId}']");

    private static ILocator RowOf(SitePage page, ILocator link)
        => page.Page.Locator("li, tr, .card").Filter(new() { Has = link }).Last;

    // Clicks 'Download the bank file' in the batch's actions, opening its menu first when the actions are a menu.
    private static async Task<string> DownloadAsync(SitePage page, string batchId)
    {
        var link = DownloadLink(page, batchId);

        if (!await link.IsVisibleAsync())
        {
            await RowOf(page, link).Locator("[data-bs-toggle='dropdown']").First.ClickAsync();
        }

        var download = await page.Page.RunAndWaitForDownloadAsync(() => link.ClickAsync());
        var path = await download.PathAsync();

        // The batch leads to the recorded file. The browser records the link's request as aborted when it turns into a
        // download; nothing else may go wrong.
        Assert.All(page.Problems, problem => Assert.Matches("(disbursement-batches|ach-files)/download/\\w+: net::ERR_ABORTED", problem));
        page.ClearProblems();

        return await File.ReadAllTextAsync(path, Encoding.ASCII);
    }

    // The bank's complete return file: the file's first entry returned (R03, no account) and a dishonored return (R61) that
    // names its second entry.
    private static string ReturnFile(string file)
    {
        var lines = file.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        var entries = lines.Where(line => line[0] == '6').Take(2).ToList();
        var hash = entries.Sum(entry => long.Parse(entry[3..11], CultureInfo.InvariantCulture)).ToString("D10", CultureInfo.InvariantCulture);
        var credits = entries.Sum(entry => long.Parse(entry[29..39], CultureInfo.InvariantCulture)).ToString("D12", CultureInfo.InvariantCulture);
        var totals = hash + new string('0', 12) + credits;

        return string.Join(
            "\r\n",
            lines[0],
            lines.First(line => line[0] == '5'),
            ReturnEntry(entries[0]),
            string.Concat("799", "R03", entries[0][79..94], new string(' ', 6), entries[0][3..11], new string(' ', 44), "021000020000001"),
            ReturnEntry(entries[1]),
            string.Concat("799", "R61", entries[1][79..94], new string(' ', 6), entries[1][3..11], "   ", "021000020000777", "330", "03", new string(' ', 21), "021000020000002"),
            "8220" + "000004" + totals + lines.First(line => line[0] == '8')[44..],
            "9" + "000001" + "000001" + "00000004" + totals + new string(' ', 39),
            new string('9', 94),
            new string('9', 94)) + "\r\n";
    }

    // The entry as a bank sends it back: the transaction code of a returned credit, with an addenda.
    private static string ReturnEntry(string entry)
        => string.Concat("621", entry[3..78], "1", entry[79..]);

    // Seeds, for one viewport, since a file is downloaded and answered by the bank only once: a funding account set up for
    // bank files, two verified payee accounts, a released batch of their two disbursements and an open batch of a third.
    private async Task<BatchIds> SeedAsync(string key)
    {
        if (_site.Host is null)
        {
            Assert.Skip("The journey seeds its batches on the hosted site.");
        }

        await _seedLock.WaitAsync(TestContext.Current.CancellationToken);

        try
        {
            await _site.Host.EnableFeaturesAsync(
                ShellSettings.DefaultShellName,
                BankingConstants.Features.Banking,
                DisbursementsConstants.Features.Disbursements,
                DisbursementsConstants.Features.DirectDeposit);

            // Saved in a request of its own, as its page does: the catalog lists the originator only then.
            var originId = await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
            {
                var origin = await AccountAsync(services, "Payroll funding " + key, "900111222", default);
                var originators = services.GetRequiredService<INamedCatalogManager<AchOriginatorProfile>>();
                var originator = await originators.NewAsync();

                originator.Name = "Payroll funding " + key;
                originator.IsEnabled = true;
                originator.BankAccountId = origin.ItemId;
                originator.ImmediateDestinationName = "First Bank";
                originator.ImmediateOrigin = "1123456789";
                originator.ImmediateOriginName = "Contoso Ltd";
                originator.CompanyName = "Contoso Ltd";
                originator.CompanyIdentification = "1123456789";
                originator.CompanyEntryDescription = "PAYROLL";
                await originators.CreateAsync(originator);

                return origin.ItemId;
            });

            return await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
            {
                var bankAccounts = services.GetRequiredService<IBankAccountService>();
                var disbursements = services.GetRequiredService<IDisbursementService>();
                var calendar = services.GetRequiredService<IBankingCalendar>();
                var localClock = services.GetRequiredService<ILocalClock>();

                var ids = new List<string>();

                foreach (var (staffId, number, amount) in new[] { ("pat", "123456789", 1250.50m), ("lee", "555000111", 980.07m), ("kim", "777000333", 300m) })
                {
                    var payee = await AccountAsync(services, "Pay account", number, new PartyRef("Staff", staffId + key));

                    Assert.True(await bankAccounts.ChangeStatusAsync(payee, BankAccountStatus.Verified, "Called the bank"));

                    var result = await disbursements.CreateAsync(new DisbursementRequest
                    {
                        Payee = payee.Owner,
                        PayeeName = "Pat Doe",
                        Amount = amount,
                        Method = DisbursementsConstants.Methods.Ach,
                        SourceBankAccountId = originId,
                        DestinationBankAccountId = payee.ItemId,
                        IdempotencyKey = $"journey-{key}-{staffId}",
                    });

                    Assert.True(result.Succeeded, string.Join(" ", result.Errors));
                    ids.Add(result.Disbursement.ItemId);
                }

                var today = DateOnly.FromDateTime((await localClock.GetLocalNowAsync()).DateTime);
                var arrival = calendar.NextBusinessDay(today);
                var (released, problems) = await disbursements.CreateBatchAsync(DisbursementsConstants.Providers.Nacha, ids.Take(2), arrival);

                Assert.Empty(problems);
                Assert.Empty(await disbursements.ReleaseBatchAsync(released));

                var (open, _) = await disbursements.CreateBatchAsync(DisbursementsConstants.Providers.Nacha, ids.Skip(2), arrival);

                return new BatchIds(released.ItemId, open.ItemId);
            });
        }
        finally
        {
            _seedLock.Release();
        }
    }

    private static async Task<BankAccount> AccountAsync(IServiceProvider services, string name, string number, PartyRef owner)
    {
        var manager = services.GetRequiredService<IBankAccountManager>();
        var bankAccounts = services.GetRequiredService<IBankAccountService>();
        var account = await manager.NewAsync();

        account.Name = name;
        account.HolderName = owner.IsEmpty ? "Contoso Ltd" : "Pat Doe";
        account.Owner = owner;
        account.BankName = "First Bank";
        Assert.Empty(bankAccounts.ApplyNumbers(account, RoutingNumber, number));
        await manager.CreateAsync(account);

        return account;
    }

    private sealed record BatchIds(string ReleasedId, string OpenId);
}
