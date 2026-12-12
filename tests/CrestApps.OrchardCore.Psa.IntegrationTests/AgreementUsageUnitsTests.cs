using CrestApps.Core;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Psa.IntegrationTests;

/// <summary>
/// Usage in money and incidents on a real tenant (WP06-T06): a per-incident agreement counts one incident per ticket solved
/// under it, and a retainer draws the billable amounts charged to it.
/// </summary>
[Collection(PsaCollection.Name)]
public sealed class AgreementUsageUnitsTests
{
    private readonly PsaTestHost _host;

    public AgreementUsageUnitsTests(PsaTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task PerIncident_CountsSolvedTickets()
    {
        // Arrange: five incidents a month, and three tickets under the agreement of which two are solved.
        var tenant = await _host.CreateTenantAsync(AgreementsConstants.Features.Agreements, TicketsConstants.Features.Tickets);
        var agreement = await CreateAgreementAsync(_host, tenant, AgreementKinds.PerIncident, new AgreementEntitlement { Id = "inc", Kind = EntitlementKind.Incidents, Amount = 5, Period = EntitlementPeriod.Month });

        await _host.InTenantAsync(tenant, async services =>
        {
            var session = services.GetRequiredService<ISession>();
            var now = services.GetRequiredService<IClock>().UtcNow;

            foreach (var solved in new[] { (DateTime?)now.AddMinutes(-30), now.AddMinutes(-20), null })
            {
                var ticket = new ContentItem { ContentItemId = UniqueId.GenerateId(), ContentItemVersionId = UniqueId.GenerateId(), ContentType = "Ticket", Published = true, Latest = true, CreatedUtc = now.AddDays(-1), ModifiedUtc = now };
                ticket.Alter<TicketPart>(part =>
                {
                    part.AgreementId = agreement.ItemId;
                    part.AccountId = agreement.AccountId;
                    part.SolvedUtc = solved;
                });

                await session.SaveAsync(ticket);
            }
        });

        // Act
        var balance = await BalanceAsync(tenant, agreement.ItemId);

        // Assert
        Assert.Equal(2, balance.Current.Used);
        Assert.Equal(3, balance.Current.Left);
    }

    [Fact]
    public async Task Retainer_DrawsBilledAmounts()
    {
        // Arrange: a retainer of 1,000.00 a month, and two billable items of the account, one charged to it.
        var tenant = await _host.CreateTenantAsync(AgreementsConstants.Features.Agreements, InvoicingConstants.Features.Billing);
        var agreement = await CreateAgreementAsync(_host, tenant, AgreementKinds.Retainer, new AgreementEntitlement { Id = "money", Kind = EntitlementKind.Money, Amount = 1000, Period = EntitlementPeriod.Month });

        await _host.InTenantAsync(tenant, async services =>
        {
            var items = services.GetRequiredService<IBillableItemManager>();
            var today = DateOnly.FromDateTime(services.GetRequiredService<IClock>().UtcNow);

            foreach (var (description, amount, charged) in new[] { ("Charged", 300m, true), ("Not charged", 500m, false) })
            {
                var item = await items.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
                item.Party = new PartyRef(PartyKinds.Account, agreement.AccountId);
                item.PartyName = "Contoso";
                item.Kind = DocumentLineKind.Expense;
                item.Date = today;
                item.Description = description;
                item.Quantity = 1;
                item.UnitCost = amount;
                item.Currency = "USD";

                if (charged)
                {
                    item.Put(new AgreementCharge { AgreementId = agreement.ItemId });
                }

                await items.CreateAsync(item, TestContext.Current.CancellationToken);
            }
        });

        // Act
        var balance = await BalanceAsync(tenant, agreement.ItemId);

        // Assert
        Assert.Equal(300m, balance.Current.Used);
        Assert.Equal(700m, balance.Current.Left);
    }

    internal static Task<Agreement> CreateAgreementAsync(PsaTestHost host, PsaTenant tenant, string kind, params AgreementEntitlement[] entitlements)
        => CreateAgreementForAsync(host, tenant, null, kind, entitlements);

    internal static Task<Agreement> CreateAgreementForAsync(PsaTestHost host, PsaTenant tenant, string accountId, string kind, params AgreementEntitlement[] entitlements)
        => host.InTenantAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var agreement = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            agreement.Name = kind + " agreement";
            agreement.AccountId = accountId ?? "acc-" + UniqueId.GenerateId()[..8];
            agreement.Kind = kind;
            agreement.Currency = "USD";
            agreement.Status = AgreementStatus.Active;
            agreement.TimeZoneId = "UTC";
            agreement.StartDate = DateOnly.FromDateTime(services.GetRequiredService<IClock>().UtcNow).AddMonths(-1);
            agreement.Entitlements = [.. entitlements];
            agreement.CoverageRules = [new CoverageRule { Include = true }];

            var validation = await manager.ValidateAsync(agreement, TestContext.Current.CancellationToken);
            Assert.True(validation.Succeeded, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));
            await manager.CreateAsync(agreement, TestContext.Current.CancellationToken);

            return agreement;
        });

    private Task<EntitlementBalance> BalanceAsync(PsaTenant tenant, string agreementId)
        => _host.InTenantAsync(tenant, async services =>
        {
            var stored = await services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreementId, TestContext.Current.CancellationToken);

            return (await services.GetRequiredService<IAgreementBalanceService>().GetEntitlementBalancesAsync(stored, cancellationToken: TestContext.Current.CancellationToken)).Single();
        });
}
