using CrestApps.OrchardCore.Agreements.Drivers;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.ViewModels;
using CrestApps.OrchardCore.Invoicing.Models;
using static CrestApps.OrchardCore.Tests.Agreements.Billing.AgreementBillingKit;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// The overage rate a person enters for an entitlement, and what an agreement bills over its life: each recurring line as
/// often as it says, the last part of a period when the agreement ends, and nothing more once it is canceled.
/// </summary>
public sealed class AgreementBillingOverageTests
{
    [Fact]
    public async Task OverAYear_EachLineIsBilledAsOftenAsItSays()
    {
        // Arrange (300 a month, 90 a quarter and 1,000 a year, from 1 January)
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.StartDate = new DateOnly(2027, 1, 1);
            item.Additions =
            [
                Line("monthly"),
                Line("quarterly", 90m, frequency: AdditionFrequency.Quarter),
                Line("yearly", 1000m, frequency: AdditionFrequency.Year),
            ];
        });

        // Act (billed twice on the first and once in the middle of every month)
        for (var month = 1; month <= 12; month++)
        {
            foreach (var day in new[] { 1, 1, 15 })
            {
                kit.Now = new DateTime(2027, month, day, 9, 0, 0, DateTimeKind.Utc);
                await kit.SyncDueAsync();
            }
        }

        // Assert
        var charges = (await kit.FindAsync(agreement.ItemId)).Charges;
        Assert.Equal(12, charges.Count(charge => charge.Key.StartsWith("line:monthly|", StringComparison.Ordinal)));
        Assert.Equal(
            ["2027-01-01", "2027-04-01", "2027-07-01", "2027-10-01"],
            charges.Where(charge => charge.Key.StartsWith("line:quarterly|", StringComparison.Ordinal)).Select(charge => charge.Key.Split('|')[^1]).Order());
        Assert.Single(charges, charge => charge.Key.StartsWith("line:yearly|", StringComparison.Ordinal));
        Assert.Equal((12 * 300m) + (4 * 90m) + 1000m, (await kit.InvoicesAsync()).Sum(invoice => invoice.Totals.Total));
    }

    // Nothing renews it, so nobody else bills the rest of the month: a line that isn't split by days bills it whole.
    [Theory]
    [InlineData(AdditionProRata.Daily, 150)]
    [InlineData(AdditionProRata.None, 300)]
    public async Task AnAgreementThatEndsInsideAMonth_BillsThatMonthInArrears_Once(AdditionProRata proRata, int expected)
    {
        // Arrange (300 at the end of each month, up to 15 November)
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.EndDate = new DateOnly(2026, 11, 15);
            item.Additions = [Line(timing: AdditionTiming.Arrears, proRata: proRata)];
        });
        var before = await kit.InvoicesAsync();

        // Act (its last day, the day after, the end of the month and the next month)
        foreach (var day in new DateOnly[] { new(2026, 11, 15), new(2026, 11, 16), new(2026, 11, 30), new(2026, 12, 31) })
        {
            kit.Now = day.ToDateTime(new TimeOnly(9, 0), DateTimeKind.Utc);
            await kit.RunLifecycleAsync();
            await kit.TellAsync();
            await kit.SyncDueAsync();
        }

        // Assert
        Assert.Empty(before);
        Assert.Equal(AgreementStatus.Expired, (await kit.FindAgreementAsync(agreement.ItemId)).Status);
        Assert.Equal((decimal)expected, Assert.Single(await kit.InvoicesAsync()).Totals.Total);
    }

    // As an editor or an import saves it, without the command that cancels.
    [Fact]
    public async Task SavedAsCanceled_ThePlanStops_AndNothingMoreIsBilled()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var plan = await kit.PlanOfAsync(agreement.ItemId);

        // Act
        await kit.ChangeAsync(agreement.ItemId, item =>
        {
            item.Status = AgreementStatus.Canceled;
            item.CanceledUtc = kit.Now;
        });
        await kit.TellAsync();
        await kit.SyncAsync(agreement.ItemId);

        foreach (var month in new[] { 12, 13, 14 })
        {
            kit.Now = new DateTime(2026, 1, 1, 9, 0, 0, DateTimeKind.Utc).AddMonths(month - 1);
            await kit.SyncDueAsync();
        }

        // Assert
        Assert.Equal(RecurringPlanStatus.Active, plan.Status);
        Assert.Equal(RecurringPlanStatus.Canceled, (await kit.FindPlanAsync(plan.ItemId)).Status);
        Assert.Single(await kit.InvoicesAsync());
    }

    [Fact]
    public void EntitlementsEditor_SetsTheOverageRateOfHoursOnly()
    {
        // Arrange: a new hours row and a new incidents row, both with a rate, and an hours row whose rate is cleared.
        var stored = new AgreementEntitlement { Id = "old", Kind = EntitlementKind.Hours, Amount = 600, OverageRate = 120m };
        var rows = new[]
        {
            new EntitlementRowViewModel { Kind = EntitlementKind.Hours, Amount = 10, OverageRate = 150m },
            new EntitlementRowViewModel { Kind = EntitlementKind.Incidents, Amount = 5, OverageRate = 80m },
            new EntitlementRowViewModel { Id = "old", Kind = EntitlementKind.Hours, Amount = 10, OverageRate = null },
        };

        // Act
        var entitlements = AgreementEntitlementRows.Apply([stored], rows, purchasedUtc: null, setsPrices: true);
        var row = AgreementEntitlementRows.ToRow(entitlements[0]);

        // Assert
        Assert.Equal([150m, null, null], entitlements.Select(entitlement => entitlement.OverageRate));
        Assert.Equal(150m, row.OverageRate);
    }

    [Fact]
    public void EntitlementsEditor_KeepsTheOverageRate_OfSomeoneWhoMayNotSeePrices()
    {
        // Arrange
        var stored = new AgreementEntitlement { Id = "old", Kind = EntitlementKind.Hours, Amount = 600, OverageRate = 120m };
        var rows = new[]
        {
            new EntitlementRowViewModel { Id = "old", Kind = EntitlementKind.Hours, Amount = 20, OverageRate = 1m },
            new EntitlementRowViewModel { Kind = EntitlementKind.Hours, Amount = 10, OverageRate = 1m },
        };

        // Act
        var entitlements = AgreementEntitlementRows.Apply([stored], rows, purchasedUtc: null, setsPrices: false);

        // Assert
        Assert.Equal([1200m, 600m], entitlements.Select(entitlement => entitlement.Amount));
        Assert.Equal([120m, null], entitlements.Select(entitlement => entitlement.OverageRate));
    }
}
