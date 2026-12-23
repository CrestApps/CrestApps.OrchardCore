using System.Text;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Ach.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Banking.IntegrationTests;

/// <summary>
/// Payroll's own sample, run on a real site: it brings its originator, and its people are paid by bank file as before.
/// </summary>
[Collection(BankingSiteCollection.Name)]
public sealed class PayrollDirectDepositTests
{
    private readonly BankingSiteFixture _site;

    public PayrollDirectDepositTests(BankingSiteFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task ThePayrollSample_PaysItsPeopleByBankFile()
    {
        // Arrange
        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, "OrchardCore.Recipes", "CrestApps.OrchardCore.Payroll");
        await _site.Host.InTenantAsync(tenant.Name, services => OrchardTestHost.RunHarvestedRecipeAsync(services, "PayrollSample"));

        // Act: one deposit to each verified account, as a pay run makes them.
        var (batch, content, amounts) = await _site.Host.InTenantAsync(tenant.Name, async services =>
        {
            var originator = Assert.Single(await services.GetRequiredService<INamedCatalog<AchOriginatorProfile>>().GetAllAsync());
            var disbursements = services.GetRequiredService<IDisbursementService>();
            var payAccounts = (await services.GetRequiredService<IBankAccountManager>().GetAllAsync())
                .Where(account => !account.Owner.IsEmpty && account.Status == BankAccountStatus.Verified)
                .ToList();
            var ids = new List<string>();
            var cents = new List<long>();

            foreach (var account in payAccounts)
            {
                var amount = 1500.25m + ids.Count;
                var result = await disbursements.CreateAsync(new DisbursementRequest
                {
                    Payee = account.Owner,
                    PayeeName = account.HolderName,
                    Amount = amount,
                    Method = DisbursementsConstants.Methods.Ach,
                    SourceBankAccountId = originator.BankAccountId,
                    DestinationBankAccountId = account.ItemId,
                    SourceKind = "PayStatement",
                    SourceId = "statement" + ids.Count,
                    AccessScope = "contoso",
                });

                Assert.True(result.Succeeded, string.Join(" ", result.Errors));
                ids.Add(result.Disbursement.ItemId);
                cents.Add((long)(amount * 100));
            }

            var (created, problems) = await disbursements.CreateBatchAsync(DisbursementsConstants.Providers.Nacha, ids, await BankingSeed.ArrivalAsync(services), "PAYROLL");

            Assert.Empty(problems);
            Assert.Empty(await disbursements.ReleaseBatchAsync(created));

            var files = services.GetRequiredService<IAchFileService>();
            var file = await files.FindByGroupAsync(DisbursementsConstants.AchOwnerKind, created.ItemId);

            return (created, await files.DownloadAsync(file.ItemId), cents);
        });

        // Assert
        var read = new AchFileReader().Read(Encoding.ASCII.GetString(content));
        var paid = Assert.Single(read.File.Batches);

        Assert.Empty(read.Problems);
        Assert.Equal((DisbursementBatchStatus.Released, 3), (batch.Status, amounts.Count));
        Assert.Equal(("PPD", "PAYROLL"), (paid.Header.SecCode, paid.Header.CompanyEntryDescription));
        Assert.Equal(amounts.Order(), paid.Entries.Select(entry => entry.AmountCents).Order());
    }
}
