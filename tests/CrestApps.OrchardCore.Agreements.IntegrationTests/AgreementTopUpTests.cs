using CrestApps.Core;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Agreements.IntegrationTests;

/// <summary>
/// Automatic top-ups on a real tenant and database (WP06-T08): an entitlement past its threshold buys one top-up a
/// period, even when two runs race for it.
/// </summary>
[Collection(AgreementsCollection.Name)]
public sealed class AgreementTopUpTests
{
    private readonly AgreementsTestHost _host;

    public AgreementTopUpTests(AgreementsTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task TopUp_OncePerThresholdAndPeriod()
    {
        // Arrange: five incidents a month, topped up by five at 60%; three tickets solved under it this month.
        var tenant = await _host.CreateTenantAsync(AgreementsConstants.Features.Agreements, TicketsConstants.Features.Tickets);
        var agreement = await AgreementUsageUnitsTests.CreateAgreementAsync(_host, tenant, AgreementKinds.PerIncident, new AgreementEntitlement
        {
            Id = "inc",
            Kind = EntitlementKind.Incidents,
            Amount = 5,
            Period = EntitlementPeriod.Month,
            TopUp = new EntitlementTopUp { ThresholdPercent = 60, Amount = 5, ValidMonths = 1 },
        });

        await _host.InTenantAsync(tenant, async services =>
        {
            var session = services.GetRequiredService<ISession>();
            var now = services.GetRequiredService<IClock>().UtcNow;

            for (var solved = 0; solved < 3; solved++)
            {
                var ticket = new ContentItem { ContentItemId = UniqueId.GenerateId(), ContentItemVersionId = UniqueId.GenerateId(), ContentType = "Ticket", Published = true, Latest = true, CreatedUtc = now.AddHours(-2), ModifiedUtc = now };
                ticket.Alter<TicketPart>(part =>
                {
                    part.AgreementId = agreement.ItemId;
                    part.AccountId = agreement.AccountId;
                    part.SolvedUtc = now.AddMinutes(-30 + solved);
                });

                await session.SaveAsync(ticket);
            }
        });

        // Act: two runs at once, then a third.
        var runs = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => TopUpDueAsync(agreement.ItemId, tenant)));
        var third = await TopUpDueAsync(agreement.ItemId, tenant);
        var stored = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreement.ItemId, TestContext.Current.CancellationToken).AsTask());

        // Assert
        Assert.Equal(1, runs.Sum() + third);
        var purchase = Assert.Single(stored.Entitlements[0].Purchases);
        Assert.Equal(5m, purchase.Amount);
        Assert.NotNull(purchase.TopUpKey);
    }

    private Task<int> TopUpDueAsync(string agreementId, TestTenant tenant)
        => _host.InTenantAsync(tenant, async services => await services.GetRequiredService<IAgreementTopUpService>().TopUpDueAsync(
            await services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreementId, TestContext.Current.CancellationToken),
            TestContext.Current.CancellationToken));
}
