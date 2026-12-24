using CrestApps.Core.Services;
using CrestApps.OrchardCore.Ach.Services;
using CrestApps.OrchardCore.Banking;
using CrestApps.OrchardCore.Banking.AchOrigination;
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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.PlaywrightTests.Banking;

/// <summary>
/// "Send to the bank" gives the file to the bank connection. The confirm dialog submits the form of a button to the address
/// of the form, so until it became a link that posts to its own address, the page only reloaded and the bank got nothing.
/// </summary>
public sealed class AchFileSendTests
{
    private readonly SiteFixture _site;

    public AchFileSendTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task SendToTheBank_AsksAndThenGivesTheFileToTheBankOnce(string viewportName)
    {
        // Arrange
        var file = await FileAsync("send-" + viewportName);

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));
        var response = await page.GotoAsync($"Admin/banking/ach-files/details/{file.ItemId}");

        Assert.True(response?.Ok, $"The page answered {response?.Status}.");

        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();

        await page.ScreenshotAsync("ach-file-send");
        PageAssert.NoFindings("ach-file-send", page, accessibility, ux, []);

        // Act: nothing is sent before the answer.
        var send = page.Page.Locator(".action-bar-bottom").GetByText("Send to the bank", new() { Exact = true });

        await send.ClickAsync();
        await Assertions.Expect(page.Page.Locator(".modal.show .modal-body")).ToContainTextAsync("through Journey bank now?");
        Assert.Equal(0, JourneyBankConnection.CountOf(file.FileName));
        await page.Page.Locator(".modal.show #modalOkButton").ClickAsync();

        // Assert
        await Assertions.Expect(page.Page.GetByText("The file was sent to the bank.")).ToBeVisibleAsync();
        await Assertions.Expect(send).ToHaveCountAsync(0);
        Assert.Equal(1, JourneyBankConnection.CountOf(file.FileName));
    }

    private async Task<AchOriginatedFile> FileAsync(string key)
    {
        if (_site.Host is null)
        {
            Assert.Skip("The test makes its file on the hosted site.");
        }

        await _site.Host.EnableFeaturesAsync(
            ShellSettings.DefaultShellName,
            BankingConstants.Features.Banking,
            DisbursementsConstants.Features.Disbursements,
            AchOriginationConstants.Features.AchOrigination,
            DisbursementsConstants.Features.DirectDeposit);

        // The originator is saved in a request of its own, as its page does: the catalog lists it only then.
        var originId = await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var origin = await AccountAsync(services, "Funding " + key, "900111222", default);
            var manager = services.GetRequiredService<INamedCatalogManager<AchOriginatorProfile>>();
            var profile = await manager.NewAsync();

            profile.Name = origin.Name;
            profile.IsEnabled = true;
            profile.BankAccountId = origin.ItemId;
            profile.ImmediateOrigin = "1123456789";
            profile.CompanyName = "CONTOSO LTD";
            profile.CompanyIdentification = "1123456789";
            profile.CompanyEntryDescription = "PAYROLL";
            profile.TransportName = JourneyBankConnection.TransportName;
            Assert.True((await manager.ValidateAsync(profile)).Succeeded);
            await manager.CreateAsync(profile);

            return origin.ItemId;
        });

        var batchId = await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var disbursements = services.GetRequiredService<IDisbursementService>();
            var payee = await AccountAsync(services, "Pay account " + key, "123456780", new PartyRef("Staff", key));

            Assert.True(await services.GetRequiredService<IBankAccountService>().ChangeStatusAsync(payee, BankAccountStatus.Verified, "Called the bank"));

            var result = await disbursements.CreateAsync(new DisbursementRequest
            {
                Payee = payee.Owner,
                PayeeName = "Pat Doe",
                Amount = 125m,
                Method = DisbursementsConstants.Methods.Ach,
                SourceBankAccountId = originId,
                DestinationBankAccountId = payee.ItemId,
                IdempotencyKey = key,
            });

            Assert.True(result.Succeeded, string.Join(" ", result.Errors));

            var today = DateOnly.FromDateTime((await services.GetRequiredService<ILocalClock>().GetLocalNowAsync()).DateTime);
            var arrival = services.GetRequiredService<IBankingCalendar>().NextBusinessDay(today);
            var (batch, problems) = await disbursements.CreateBatchAsync(DisbursementsConstants.Providers.Nacha, [result.Disbursement.ItemId], arrival);

            Assert.Empty(problems);
            Assert.Empty(await disbursements.ReleaseBatchAsync(batch));

            return batch.ItemId;
        });

        return await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, services =>
            services.GetRequiredService<IAchFileService>().FindByGroupAsync(DisbursementsConstants.AchOwnerKind, batchId));
    }

    private static async Task<BankAccount> AccountAsync(IServiceProvider services, string name, string number, PartyRef owner)
    {
        var manager = services.GetRequiredService<IBankAccountManager>();
        var account = await manager.NewAsync();

        account.Name = name;
        account.HolderName = owner.IsEmpty ? "Contoso Ltd" : "Pat Doe";
        account.Owner = owner;
        account.BankName = "First Bank";
        Assert.Empty(services.GetRequiredService<IBankAccountService>().ApplyNumbers(account, "021000021", number));
        await manager.CreateAsync(account);

        return account;
    }
}
