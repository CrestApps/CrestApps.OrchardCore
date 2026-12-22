using CrestApps.Core.Services;
using CrestApps.OrchardCore.Ach.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Banking.IntegrationTests;

/// <summary>
/// Adds accounts, originators and batches through the services a site uses.
/// </summary>
internal static class BankingSeed
{
    public const string RoutingNumber = "021000021";

    public static async Task<BankAccount> AccountAsync(IServiceProvider services, string name, string number, PartyRef owner = default)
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

        if (!owner.IsEmpty)
        {
            Assert.True(await bankAccounts.ChangeStatusAsync(account, BankAccountStatus.Verified, "Called the bank"));
        }

        return account;
    }

    public static async Task<AchOriginatorProfile> OriginatorAsync(IServiceProvider services, BankAccount account, string immediateOrigin = "1123456789")
    {
        var manager = services.GetRequiredService<INamedCatalogManager<AchOriginatorProfile>>();
        var profile = await manager.NewAsync();

        profile.Name = account.Name;
        profile.IsEnabled = true;
        profile.BankAccountId = account.ItemId;
        profile.ImmediateOrigin = immediateOrigin;
        profile.CompanyName = "CONTOSO LTD";
        profile.CompanyIdentification = "1123456789";
        profile.CompanyEntryDescription = "PAYROLL";
        Assert.True((await manager.ValidateAsync(profile)).Succeeded);
        await manager.CreateAsync(profile);

        return profile;
    }

    public static async Task<DateOnly> ArrivalAsync(IServiceProvider services)
    {
        var today = DateOnly.FromDateTime((await services.GetRequiredService<ILocalClock>().GetLocalNowAsync()).DateTime);

        return services.GetRequiredService<IBankingCalendar>().NextBusinessDay(today);
    }

    /// <summary>
    /// Adds a released batch of one disbursement per amount. The originator is saved in a request of its own, as its page
    /// does: the catalog lists it only then.
    /// </summary>
    public static async Task<SeededBatch> BatchAsync(BankingSiteFixture site, string key, params decimal[] amounts)
    {
        var originId = await site.InTenantAsync(async services =>
        {
            var origin = await AccountAsync(services, "Funding " + key, "900111222");

            await OriginatorAsync(services, origin);

            return origin.ItemId;
        });

        return await site.InTenantAsync(services => BatchAsync(services, key, originId, amounts));
    }

    private static async Task<SeededBatch> BatchAsync(IServiceProvider services, string key, string originId, decimal[] amounts)
    {
        var disbursements = services.GetRequiredService<IDisbursementService>();
        var payees = new List<string>();
        var ids = new List<string>();

        for (var index = 0; index < amounts.Length; index++)
        {
            var payee = await AccountAsync(services, $"Pay account {key} {index}", "12345678" + index, new PartyRef("Staff", key + index));
            var result = await disbursements.CreateAsync(new DisbursementRequest
            {
                Payee = payee.Owner,
                PayeeName = "Pat Doe",
                Amount = amounts[index],
                Method = DisbursementsConstants.Methods.Ach,
                SourceBankAccountId = originId,
                DestinationBankAccountId = payee.ItemId,
                IdempotencyKey = $"{key}-{index}",
            });

            Assert.True(result.Succeeded, string.Join(" ", result.Errors));
            payees.Add(payee.ItemId);
            ids.Add(result.Disbursement.ItemId);
        }

        var (batch, problems) = await disbursements.CreateBatchAsync(DisbursementsConstants.Providers.Nacha, ids, await ArrivalAsync(services));

        Assert.Empty(problems);
        Assert.Empty(await disbursements.ReleaseBatchAsync(batch));

        return new SeededBatch(batch.ItemId, ids, payees);
    }

    internal sealed record SeededBatch(string BatchId, IReadOnlyList<string> DisbursementIds, IReadOnlyList<string> PayeeAccountIds);
}
