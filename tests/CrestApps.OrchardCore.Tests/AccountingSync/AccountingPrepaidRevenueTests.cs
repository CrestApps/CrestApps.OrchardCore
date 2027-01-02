using CrestApps.OrchardCore.AccountingSync;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.WorkQueues;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.AccountingSync;

/// <summary>
/// Deferred revenue. A prepaid agreement's usage is valued at what was prepaid
/// and exported once per ended period, as a journal from deferred revenue to revenue; the invoice line of a block's fee
/// goes to the deferred revenue item.
/// </summary>
public sealed class AccountingPrepaidRevenueTests
{
    [Fact]
    public async Task PrepaidUsage_ExportedPerPeriod()
    {
        // Arrange: a block of 10 hours a month for 1,500 a month. October used 8 hours and let 2 lapse; November has not
        // ended (the clock is Monday 16 November 2026).
        await using var harness = await AccountingSyncHarness.CreateAsync(settings =>
        {
            settings.ExportPrepaidUsage = true;
            settings.DeferredRevenueAccountId = "2400";
            settings.RevenueAccountId = "4000";
        });

        var agreement = BlockOfHours();
        var balance = new EntitlementBalance
        {
            Entitlement = agreement.Entitlements[0],
            Periods =
            [
                new EntitlementPeriodBalance { Start = new DateOnly(2026, 9, 1), End = new DateOnly(2026, 9, 30), Allowance = 600m, Used = 600m, FromAllowance = 600m },
                new EntitlementPeriodBalance { Start = new DateOnly(2026, 10, 1), End = new DateOnly(2026, 10, 31), Allowance = 600m, Used = 540m, FromAllowance = 480m, Overage = 60m },
                new EntitlementPeriodBalance { Start = new DateOnly(2026, 11, 1), End = new DateOnly(2026, 11, 30), Allowance = 600m, Used = 120m, FromAllowance = 120m },
            ],
        };

        harness.PrepaidSources.Add(new ListedUsage(from => AgreementPrepaidRevenueSource.UsageOf(agreement, balance, MonthlyFees(), from, new DateOnly(2026, 11, 15)).ToList()));

        // Act: the nightly task runs twice, the queue in between and after.
        var first = await harness.RunAsync(services => services.GetRequiredService<IAccountingSyncService>().ExportPrepaidUsageAsync(TestContext.Current.CancellationToken));
        await harness.RunDueAsync();
        var second = await harness.RunAsync(services => services.GetRequiredService<IAccountingSyncService>().ExportPrepaidUsageAsync(TestContext.Current.CancellationToken));
        await harness.RunDueAsync();

        // Assert: September and October, each once; overage is billed on its own and not released.
        Assert.Equal(2, first);
        Assert.Equal(0, second);

        var journals = harness.Provider.Journals.OrderBy(journal => journal.Date).ToList();
        Assert.Equal(2, journals.Count);
        Assert.Equal(new DateOnly(2026, 9, 30), journals[0].Date);
        Assert.Equal(1500m, journals[0].Amount);
        Assert.Equal(new DateOnly(2026, 10, 31), journals[1].Date);
        Assert.Equal(1500m, journals[1].Amount);
        Assert.All(journals, journal =>
        {
            Assert.Equal("2400", journal.DebitAccountExternalId);
            Assert.Equal("4000", journal.CreditAccountExternalId);
            Assert.Equal("USD", journal.Currency);
        });

        var entries = (await harness.ListEntriesAsync()).OrderBy(entry => entry.PeriodEnd).ToList();
        Assert.Equal(2, entries.Count);
        Assert.All(entries, entry =>
        {
            Assert.Equal(AccountingSyncConstants.EntryKinds.DeferredRevenueRelease, entry.Kind);
            Assert.Equal(LeasedWorkItemStatus.Completed, entry.Status);
            Assert.Equal("Account:acme", entry.PartyId);
        });
        Assert.Contains("8 Hours used and 2 expired", journals[1].Memo, StringComparison.Ordinal);
    }

    [Fact]
    public void PrepaidUsage_AllowanceAtTheFee_TopUpsAtTheirPrice()
    {
        // Arrange: 10 hours a month for 1,500.00 (2.50 a minute) and top-ups of 5 hours for 900.00 (3.00 a minute).
        // October used 8 hours of the allowance and 1 hour of a top-up, and let 2 hours of the allowance lapse.
        var agreement = BlockOfHours();
        agreement.Entitlements[0].TopUp = new EntitlementTopUp { Amount = 300m, Price = 900m };

        // Act
        var usage = AgreementPrepaidRevenueSource.UsageOf(agreement, new EntitlementBalance
        {
            Entitlement = agreement.Entitlements[0],
            Periods = [new EntitlementPeriodBalance { Start = new DateOnly(2026, 10, 1), End = new DateOnly(2026, 10, 31), Allowance = 600m, Used = 540m, FromAllowance = 480m, FromPurchases = 60m }],
        }, MonthlyFees(), new DateOnly(2026, 10, 1), new DateOnly(2026, 11, 15)).Single();

        // Assert: 600 minutes of the allowance at 2.50, 60 of the top-up at 3.00.
        Assert.Equal(1500m + 180m, usage.Amount);
        Assert.Equal((9m, 2m), (usage.Used, usage.Expired));
    }

    [Fact]
    public void ATopUpUnit_IsValuedAtTheTopUpPrice_AndMoneyAtItself()
    {
        // Arrange
        var hours = BlockOfHours();
        hours.Entitlements[0].TopUp = new EntitlementTopUp { Amount = 300m, Price = 900m };
        var retainer = new Agreement
        {
            ItemId = "agr-2",
            Number = "AGR-0002",
            Kind = AgreementKinds.Retainer,
            AccountId = "acme",
            Currency = "USD",
            Entitlements = [new AgreementEntitlement { Id = "money", Name = "Retainer", Kind = EntitlementKind.Money, Amount = 2000m, Period = EntitlementPeriod.Month }],
        };

        // Act
        var hourRate = AgreementPrepaidRevenueSource.PurchaseRateOf(hours.Entitlements[0]);
        var money = AgreementPrepaidRevenueSource.UsageOf(retainer, new EntitlementBalance
        {
            Entitlement = retainer.Entitlements[0],
            Periods = [new EntitlementPeriodBalance { Start = new DateOnly(2026, 10, 1), End = new DateOnly(2026, 10, 31), Allowance = 2000m, Used = 1250m, FromAllowance = 1250m }],
        }, [], new DateOnly(2026, 10, 1), new DateOnly(2026, 11, 15)).Single();

        // Assert: 900 for 300 minutes is 3 a minute; a retainer releases what it used and what lapsed.
        Assert.Equal(3m, hourRate);
        Assert.Equal(2000m, money.Amount);
        Assert.Equal(1250m, money.Used);
        Assert.Equal(750m, money.Expired);
        Assert.Equal("agr-2:money:2026-10-01", money.Key);
    }

    [Fact]
    public void ABlockForTheWholeTerm_ReleasesWhatWasBilledForIt()
    {
        // Arrange: 100 hours from 15 January to 14 January next year, for a fee billed by the month whose quantity came
        // from a source: 3 seats, then 4 from July. One month was let go.
        var agreement = BlockOfHours();
        agreement.StartDate = new DateOnly(2026, 1, 15);
        agreement.EndDate = new DateOnly(2027, 1, 14);
        agreement.Entitlements[0].Amount = 6000m;
        agreement.Entitlements[0].Period = EntitlementPeriod.Term;
        var charges = Enumerable.Range(0, 12).Select(month => Fee(agreement.StartDate.AddMonths(month), agreement.StartDate.AddMonths(month + 1).AddDays(-1), month < 6 ? 300m : 400m)).ToList();
        charges[11].IsWaived = true;

        // Act
        var usage = AgreementPrepaidRevenueSource.UsageOf(agreement, new EntitlementBalance
        {
            Entitlement = agreement.Entitlements[0],
            Periods = [new EntitlementPeriodBalance { Start = agreement.StartDate, End = agreement.EndDate, Allowance = 6000m, Used = 6000m, FromAllowance = 6000m }],
        }, charges, new DateOnly(2027, 1, 1), new DateOnly(2027, 2, 1)).Single();

        // Assert: six months at 300 and five at 400, not thirteen months of the line's own quantity.
        Assert.Equal(3800m, usage.Amount);
    }

    [Fact]
    public void AYearlyFee_IsReleasedByTheDaysOfEachPeriod_AndNothingBilledReleasesNothing()
    {
        // Arrange: 3,650 for 2026.
        var agreement = BlockOfHours();
        var balance = new EntitlementBalance
        {
            Entitlement = agreement.Entitlements[0],
            Periods = [new EntitlementPeriodBalance { Start = new DateOnly(2026, 10, 1), End = new DateOnly(2026, 10, 31), Allowance = 600m, Used = 600m, FromAllowance = 600m }],
        };

        // Act
        var october = AgreementPrepaidRevenueSource.UsageOf(agreement, balance, [Fee(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), 3650m)], new DateOnly(2026, 10, 1), new DateOnly(2026, 11, 15)).Single();
        var unbilled = AgreementPrepaidRevenueSource.UsageOf(agreement, balance, [], new DateOnly(2026, 10, 1), new DateOnly(2026, 11, 15));

        // Assert
        Assert.Equal(310m, october.Amount);
        Assert.Empty(unbilled);
    }

    [Fact]
    public async Task APrepaidLine_GoesToTheDeferredRevenueItem()
    {
        // Arrange
        await using var harness = await AccountingSyncHarness.CreateAsync(settings => settings.DeferredRevenueItemId = "item-deferred");
        var invoice = harness.AddIssuedInvoice("inv-p", "INV-0100", 1500m);
        invoice.Lines.Add(new DocumentLine { Id = "line-2", Kind = DocumentLineKind.Service, Name = "Support block", Quantity = 1m, UnitPrice = 300m, Net = 300m, SourceType = "Agreement", SourceId = "agr-1:fee" });
        harness.PrepaidSources.Add(new ListedUsage(_ => [], line => line.SourceType == "Agreement"));

        // Act
        await harness.RunAsync(services => services.GetRequiredService<IAccountingSyncService>().ExportInvoiceAsync("inv-p", TestContext.Current.CancellationToken));
        await harness.RunDueAsync();

        // Assert
        var sent = Assert.Single(harness.Provider.CreateCalls);
        Assert.Equal(["item-default", "item-deferred"], sent.Lines.Select(line => line.ItemExternalId));
        Assert.Equal([false, true], sent.Lines.Select(line => line.Deferred));
    }

    private static List<AgreementBillingCharge> MonthlyFees()
        => [.. new[] { 9, 10, 11 }.Select(month => Fee(new DateOnly(2026, month, 1), new DateOnly(2026, month, 1).AddMonths(1).AddDays(-1), 1500m))];

    private static AgreementBillingCharge Fee(DateOnly start, DateOnly end, decimal amount)
        => new() { Key = $"line:fee:{start:yyyy-MM-dd}", Kind = AgreementBillingChargeKind.RecurringLine, ServiceStart = start, ServiceEnd = end, Amount = amount };

    private static Agreement BlockOfHours()
        => new()
        {
            ItemId = "agr-1",
            Number = "AGR-0001",
            Name = "Support block",
            Kind = AgreementKinds.BlockHours,
            Status = AgreementStatus.Active,
            AccountId = "acme",
            Currency = "USD",
            StartDate = new DateOnly(2026, 9, 1),
            Entitlements = [new AgreementEntitlement { Id = "hours", Name = "Support hours", Kind = EntitlementKind.Hours, Amount = 600m, Period = EntitlementPeriod.Month }],
            Additions = [new AgreementAddition { Id = "fee", Description = "Support block", Quantity = 1m, UnitPrice = 1500m, Frequency = AdditionFrequency.Month }],
        };

    private sealed class ListedUsage : IPrepaidRevenueSource
    {
        private readonly Func<DateOnly, IReadOnlyList<PrepaidUsage>> _usage;
        private readonly Func<DocumentLine, bool> _isPrepaid;

        public ListedUsage(Func<DateOnly, IReadOnlyList<PrepaidUsage>> usage, Func<DocumentLine, bool> isPrepaid = null)
        {
            _usage = usage;
            _isPrepaid = isPrepaid ?? (_ => false);
        }

        public Task<bool> IsPrepaidAsync(Invoice invoice, DocumentLine line, CancellationToken cancellationToken = default)
            => Task.FromResult(_isPrepaid(line));

        public Task<IReadOnlyList<PrepaidUsage>> ListUsageAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
            => Task.FromResult(_usage(from));
    }
}
