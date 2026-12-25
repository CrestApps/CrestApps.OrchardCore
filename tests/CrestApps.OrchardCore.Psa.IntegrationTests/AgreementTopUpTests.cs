using CrestApps.Core;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Psa.IntegrationTests;

/// <summary>
/// Automatic top-ups on a real tenant and database (WP06-T08): a retainer past its threshold buys one top-up a period,
/// even when two runs race for it.
/// </summary>
[Collection(PsaCollection.Name)]
public sealed class AgreementTopUpTests
{
    private readonly PsaTestHost _host;

    public AgreementTopUpTests(PsaTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task TopUp_OncePerThresholdAndPeriod()
    {
        // Arrange: 1,000.00 a month, topped up by 500.00 at 90%; 950.00 billed under it this month.
        var tenant = await _host.CreateTenantAsync(AgreementsConstants.Features.Agreements, InvoicingConstants.Features.Billing);
        var agreement = await AgreementUsageUnitsTests.CreateAgreementAsync(_host, tenant, AgreementKinds.Retainer, new AgreementEntitlement
        {
            Id = "money",
            Kind = EntitlementKind.Money,
            Amount = 1000,
            Period = EntitlementPeriod.Month,
            TopUp = new EntitlementTopUp { ThresholdPercent = 90, Amount = 500, ValidMonths = 1 },
        });

        await _host.InTenantAsync(tenant, async services =>
        {
            var items = services.GetRequiredService<IBillableItemManager>();
            var item = await items.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            item.Party = new PartyRef(PartyKinds.Account, agreement.AccountId);
            item.PartyName = "Contoso";
            item.Kind = DocumentLineKind.Expense;
            item.Date = DateOnly.FromDateTime(services.GetRequiredService<IClock>().UtcNow);
            item.Description = "Work";
            item.Quantity = 1;
            item.UnitCost = 950;
            item.Currency = "USD";
            item.Put(new AgreementCharge { AgreementId = agreement.ItemId });
            await items.CreateAsync(item, TestContext.Current.CancellationToken);
        });

        // Act: two runs at once, then a third.
        var runs = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => TopUpDueAsync(agreement.ItemId, tenant)));
        var third = await TopUpDueAsync(agreement.ItemId, tenant);
        var stored = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreement.ItemId, TestContext.Current.CancellationToken).AsTask());

        // Assert
        Assert.Equal(1, runs.Sum() + third);
        var purchase = Assert.Single(stored.Entitlements[0].Purchases);
        Assert.Equal(500m, purchase.Amount);
        Assert.NotNull(purchase.TopUpKey);
    }

    private Task<int> TopUpDueAsync(string agreementId, PsaTenant tenant)
        => _host.InTenantAsync(tenant, async services => await services.GetRequiredService<IAgreementTopUpService>().TopUpDueAsync(
            await services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreementId, TestContext.Current.CancellationToken),
            TestContext.Current.CancellationToken));
}
