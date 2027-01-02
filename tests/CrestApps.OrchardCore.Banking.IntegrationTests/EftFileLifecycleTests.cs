using System.Text;
using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Banking.EftOrigination;
using CrestApps.OrchardCore.Banking.EftOrigination.Models;
using CrestApps.OrchardCore.Banking.EftOrigination.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Banking.IntegrationTests;

/// <summary>
/// An EFT file on a real site, beside ACH: what each request saves is what the next one reads.
/// </summary>
[Collection(BankingSiteCollection.Name)]
public sealed class EftFileLifecycleTests
{
    private readonly BankingSiteFixture _site;

    public EftFileLifecycleTests(BankingSiteFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task ACanadianBatch_IsReleasedTakenSentAndSettled_EachInItsOwnRequest()
    {
        // Arrange
        var originId = await _site.InTenantAsync(async services =>
        {
            var origin = await AccountAsync(services, "Canadian funding", "7654321", default);
            var manager = services.GetRequiredService<INamedCatalogManager<EftOriginatorProfile>>();
            var profile = await manager.NewAsync();

            profile.Name = "Canadian payroll";
            profile.BankAccountId = origin.ItemId;
            profile.Format = EftOriginationConstants.Formats.Cpa005;
            profile.Put(new Cpa005OriginatorSettings { OriginatorId = "CONTOSO001", DestinationDataCentre = "00610", ShortName = "CONTOSO", LongName = "Contoso Ltd", FirstFileCreationNumber = 41 });
            Assert.True((await manager.ValidateAsync(profile)).Succeeded);
            await manager.CreateAsync(profile);

            return origin.ItemId;
        });

        var batchId = await _site.InTenantAsync(async services =>
        {
            var disbursements = services.GetRequiredService<IDisbursementService>();
            var origin = await services.GetRequiredService<IBankAccountManager>().FindByIdAsync(originId);
            var payee = await AccountAsync(services, "Pay account", "1234567", new PartyRef("Staff", "eft-pat"));
            var provider = disbursements.Providers.Single(provider => provider.Name == DisbursementsConstants.Providers.Eft);
            var created = await disbursements.CreateAsync(new DisbursementRequest
            {
                Payee = payee.Owner,
                PayeeName = "Pat Doe",
                Amount = 1250.50m,
                Method = await disbursements.FindBankTransferMethodAsync(origin),
                Purpose = BankPaymentPurposes.Payroll,
                SourceBankAccountId = originId,
                DestinationBankAccountId = payee.ItemId,
                IdempotencyKey = "eft-lifecycle",
            });

            Assert.True(created.Succeeded, string.Join(" ", created.Errors));

            var arrival = await provider.GetNextArrivalDateAsync(originId, DateOnly.FromDateTime(DateTime.Now));
            var (batch, problems) = await disbursements.CreateBatchAsync(provider.Name, [created.Disbursement.ItemId], arrival);

            Assert.Empty(problems);

            return batch.ItemId;
        });

        // Act
        var errors = await InBatchAsync(batchId, (service, batch) => service.ReleaseBatchAsync(batch));
        var file = await _site.InTenantAsync(services => services.GetRequiredService<IDisbursementFileStore>().ReadAsync(batchId));
        var early = await InBatchAsync(batchId, (service, batch) => service.SettleBatchAsync(batch));
        var taken = await InBatchAsync(batchId, (service, batch) => service.RecordDownloadAsync(batch));
        var sent = await InBatchAsync(batchId, (service, batch) => service.MarkBatchSentAsync(batch));
        var settled = await InBatchAsync(batchId, (service, batch) => service.SettleBatchAsync(batch));

        // Assert
        Assert.Empty(errors);
        Assert.Equal((0, true, true, 1), (early, taken, sent, settled));
        var lines = Encoding.ASCII.GetString(file).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.StartsWith("A000000001CONTOSO0010041", lines[0], StringComparison.Ordinal);
        Assert.Equal("200" + "0000125050", lines[1].Substring(24, 13));
        var (status, downloaded, delivered) = await InBatchAsync(batchId, (_, batch) => Task.FromResult((batch.Status, batch.DownloadedUtc, batch.DeliveredUtc)));
        Assert.Equal(DisbursementBatchStatus.Settled, status);
        Assert.NotNull(downloaded);
        Assert.NotNull(delivered);

        // The next number, and one set by hand, are kept between requests too.
        var (last, next) = await NumbersAsync();
        Assert.Equal((41, 42), (last, next));
        await _site.InTenantAsync(async services => Assert.Null(await services.GetRequiredService<IEftFileService>().SetNextNumberAsync(await OriginatorAsync(services), 9)));
        Assert.Equal((8, 9), await NumbersAsync());

        Task<(int? Last, int? Next)> NumbersAsync()
            => _site.InTenantAsync(async services =>
            {
                var files = services.GetRequiredService<IEftFileService>();
                var originator = await OriginatorAsync(services);

                return (await files.GetLastNumberAsync(originator), await files.GetNextNumberAsync(originator));
            });

        Task<EftOriginatorProfile> OriginatorAsync(IServiceProvider services)
            => services.GetRequiredService<IEftFileService>().FindOriginatorAsync(originId);
    }

    private Task<T> InBatchAsync<T>(string batchId, Func<IDisbursementService, DisbursementBatch, Task<T>> act)
        => _site.InTenantAsync(async services => await act(
            services.GetRequiredService<IDisbursementService>(),
            await services.GetRequiredService<IDisbursementBatchManager>().FindByIdAsync(batchId)));

    private static async Task<BankAccount> AccountAsync(IServiceProvider services, string name, string number, PartyRef owner)
    {
        var manager = services.GetRequiredService<IBankAccountManager>();
        var bankAccounts = services.GetRequiredService<IBankAccountService>();
        var account = await manager.NewAsync();

        account.Name = name;
        account.HolderName = owner.IsEmpty ? "Contoso Ltd" : "Pat Doe";
        account.Owner = owner;
        account.BankName = "First Bank";
        account.Country = "CA";
        account.Currency = "CAD";
        Assert.Empty(bankAccounts.ApplyNumbers(account, "12345-001", number));
        await manager.CreateAsync(account);

        if (!owner.IsEmpty)
        {
            Assert.True(await bankAccounts.ChangeStatusAsync(account, BankAccountStatus.Verified, "Void cheque"));
        }

        return account;
    }
}
