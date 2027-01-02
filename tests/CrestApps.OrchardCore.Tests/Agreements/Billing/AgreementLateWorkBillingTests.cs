using CrestApps.Core;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.Extensions.DependencyInjection;
using static CrestApps.OrchardCore.Tests.Agreements.Billing.AgreementBillingKit;

namespace CrestApps.OrchardCore.Tests.Agreements.Billing;

/// <summary>
/// Time logged after its period closed is billed once, where it counts: on its own after the agreement ended, and with the
/// first period of the renewal when it was renewed. What an amendment changed of the billing is told in words.
/// </summary>
public sealed class AgreementLateWorkBillingTests
{
    [Fact]
    public async Task LateWorkOfAnAgreementThatEnded_IsBilledOncePerRecord()
    {
        // Arrange (ten hours in November, the agreement's only month, closed unused)
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.EndDate = new DateOnly(2026, 11, 30);
            item.Entitlements = [Hours()];
        });
        await RunOnAsync(kit, agreement.ItemId, new DateOnly(2026, 12, 4));
        var closed = await kit.InvoicesAsync();

        // Act (twelve hours are logged late, the first ten of them covered, and another one a day after)
        kit.Usage.Add((agreement.ItemId, new DateTime(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc), 720));
        await RunOnAsync(kit, agreement.ItemId, new DateOnly(2026, 12, 5));
        kit.Usage.Add((agreement.ItemId, new DateTime(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc), 60));
        await RunOnAsync(kit, agreement.ItemId, new DateOnly(2026, 12, 6));
        await RunOnAsync(kit, agreement.ItemId, new DateOnly(2026, 12, 7));

        // Assert
        var record = await kit.FindAsync(agreement.ItemId);
        var invoices = await kit.InvoicesAsync();
        var period = $"overage:{agreement.ItemId}:h:2026-11-01:late:";
        Assert.Empty(closed);
        Assert.Equal([240m, 120m], invoices.Select(invoice => invoice.Totals.Total));
        Assert.Equal([period + "1", period + "2"], record.Charges.Select(charge => charge.Key));
        Assert.Equal((new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)), (record.Charges[0].ServiceStart.Value, record.Charges[0].ServiceEnd.Value));
        Assert.Equal("Logged after the period closed", Assert.Single(invoices[0].Lines).Description);
    }

    // One suspended when it reaches its end stays suspended, with its periods closed: nothing is billed until someone ends
    // the suspension, and then each thing once.
    [Theory]
    [InlineData(AgreementAction.Cancel)]
    [InlineData(AgreementAction.Resume)]
    public async Task SuspendedPastItsEnd_ItsHoursAreBilledOnceTheSuspensionIsOver(AgreementAction action)
    {
        // Arrange (twelve hours before the suspension, and one logged late)
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.EndDate = new DateOnly(2026, 11, 30);
            item.Entitlements = [Hours()];
        });
        kit.Usage.Add((agreement.ItemId, new DateTime(2026, 11, 14, 12, 0, 0, DateTimeKind.Utc), 720));
        kit.Now = new DateTime(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc);
        await kit.ApplyAsync(agreement.ItemId, AgreementAction.Suspend);
        await RunOnAsync(kit, agreement.ItemId, new DateOnly(2026, 12, 4));
        kit.Usage.Add((agreement.ItemId, new DateTime(2026, 11, 15, 12, 0, 0, DateTimeKind.Utc), 60));
        await RunOnAsync(kit, agreement.ItemId, new DateOnly(2026, 12, 5));
        var suspended = await kit.FindAgreementAsync(agreement.ItemId);
        var meanwhile = await kit.InvoicesAsync();

        // Act
        kit.Now = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);
        await kit.ApplyAsync(agreement.ItemId, action);
        await RunOnAsync(kit, agreement.ItemId, new DateOnly(2026, 12, 7));
        await RunOnAsync(kit, agreement.ItemId, new DateOnly(2026, 12, 8));

        // Assert
        Assert.Equal((AgreementStatus.Paused, true), (suspended.Status, suspended.PeriodsSettled));
        Assert.Empty(meanwhile);
        Assert.Equal(
            [($"overage:{agreement.ItemId}:h:2026-11-01", 240m), ($"overage:{agreement.ItemId}:h:2026-11-01:late:1", 120m)],
            (await kit.FindAsync(agreement.ItemId)).Charges.Select(charge => (charge.Key, charge.Amount)).Order());
        Assert.Equal(360m, (await kit.InvoicesAsync()).Sum(invoice => invoice.Totals.Total));
    }

    // What was recorded while billing was off is found by the hourly run: the agreement is watched as long as late work is.
    [Fact]
    public async Task LateWorkRecordedWhileBillingWasOff_IsBilledByTheHourlyRun()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.EndDate = new DateOnly(2026, 11, 30);
            item.Entitlements = [Hours()];
        });
        await RunOnAsync(kit, agreement.ItemId, new DateOnly(2026, 12, 4));
        var watched = (await kit.FindAsync(agreement.ItemId)).IsSettled;

        // Act (nobody is told)
        await kit.ChangeAsync(agreement.ItemId, item => item.LateAdjustments =
        [
            new AgreementLateAdjustment
            {
                Id = $"{agreement.ItemId}:h:2026-11-01:late:1",
                PeriodId = $"{agreement.ItemId}:h:2026-11-01",
                PeriodStart = new DateOnly(2026, 11, 1),
                PeriodEnd = new DateOnly(2026, 11, 30),
                EntitlementId = "h",
                EntitlementName = "Support hours",
                Kind = EntitlementKind.Hours,
                Amount = 60,
                Overage = 60,
                OverageRate = 120m,
                Currency = "USD",
            },
        ]);
        await kit.SyncDueAsync();
        await kit.SyncDueAsync();

        // Assert
        Assert.False(watched);
        Assert.Equal(120m, Assert.Single(await kit.InvoicesAsync()).Totals.Total);
    }

    [Fact]
    public async Task AnAgreementThatEnded_IsLeftAloneOnceLateWorkNoLongerCounts()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.EndDate = new DateOnly(2026, 11, 30);
            item.Entitlements = [Hours()];
        });
        await RunOnAsync(kit, agreement.ItemId, new DateOnly(2026, 12, 4));

        // Act
        await RunOnAsync(kit, agreement.ItemId, new DateOnly(2027, 3, 2));

        // Assert
        Assert.True((await kit.FindAsync(agreement.ItemId)).IsSettled);
        Assert.Empty(await kit.InvoicesAsync());
    }

    [Fact]
    public async Task LateWorkOfARenewedAgreement_IsBilledWithTheRenewalsFirstPeriod_AndOnce()
    {
        // Arrange (November goes an hour over; the renewal runs since 1 December)
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.EndDate = new DateOnly(2026, 11, 30);
            item.RenewalPolicy = new AgreementRenewalPolicy { TermMonths = 12 };
            item.Entitlements = [Hours()];
        });
        kit.Usage.Add((agreement.ItemId, new DateTime(2026, 11, 10, 12, 0, 0, DateTimeKind.Utc), 660));
        var renewed = await kit.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewAsync(agreement.ItemId, cancellationToken: TestContext.Current.CancellationToken));
        Assert.True(renewed.Succeeded, string.Join(" ", renewed.Errors));
        await RunOnAsync(kit, agreement.ItemId, new DateOnly(2026, 12, 4));
        var november = await kit.InvoicesAsync();

        // Act (two hours of November are logged late, and December uses all of its ten)
        kit.Usage.Add((agreement.ItemId, new DateTime(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc), 120));
        kit.Usage.Add((renewed.Created.ItemId, new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc), 600));
        await RunOnAsync(kit, agreement.ItemId, new DateOnly(2026, 12, 11));
        var untilItCloses = (await kit.InvoicesAsync()).Count;
        await RunOnAsync(kit, renewed.Created.ItemId, new DateOnly(2027, 1, 4));
        await RunOnAsync(kit, agreement.ItemId, new DateOnly(2027, 1, 5));

        // Assert
        var first = await kit.FindAsync(agreement.ItemId);
        var second = await kit.FindAsync(renewed.Created.ItemId);
        Assert.Equal(120m, Assert.Single(november).Totals.Total);
        Assert.Equal(1, untilItCloses);
        Assert.Equal([120m, 240m], (await kit.InvoicesAsync()).Select(invoice => invoice.Totals.Total));
        Assert.Equal($"overage:{agreement.ItemId}:h:2026-11-01", Assert.Single(first.Charges).Key);
        Assert.Equal($"overage:{renewed.Created.ItemId}:h:2026-12-01", Assert.Single(second.Charges).Key);
    }

    [Fact]
    public async Task AgreementsThatShareTheirEntitlementsIds_AreEachBilledTheirOwn()
    {
        // Arrange (as two agreements made from one type)
        await using var kit = await CreateAsync();
        var first = await kit.CreateAgreementAsync(item => item.Entitlements = [Hours()]);
        var second = await kit.CreateAgreementAsync(item => item.Entitlements = [Hours()]);
        kit.Usage.Add((first.ItemId, new DateTime(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc), 660));
        kit.Usage.Add((second.ItemId, new DateTime(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc), 720));

        // Act
        await RunOnAsync(kit, first.ItemId, new DateOnly(2026, 12, 4));
        await RunOnAsync(kit, second.ItemId, new DateOnly(2026, 12, 5));

        // Assert
        var charges = new[] { await kit.FindAsync(first.ItemId), await kit.FindAsync(second.ItemId) }.Select(record => Assert.Single(record.Charges)).ToList();
        Assert.Equal([120m, 240m], charges.Select(charge => charge.Amount));
        Assert.Equal([$"overage:{first.ItemId}:h:2026-11-01", $"overage:{second.ItemId}:h:2026-11-01"], charges.Select(charge => charge.Key));
        Assert.Equal([120m, 240m], (await kit.InvoicesAsync()).Select(invoice => invoice.Totals.Total).Order());
    }

    [Fact]
    public async Task AnAmendmentOfTheBilling_IsToldInWords()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Put(new AgreementBillingTerms { CollectionMode = AgreementCollectionMode.Manual }));

        // Act
        await kit.AmendAsync(agreement.ItemId, item => item.Put(new AgreementBillingTerms { CollectionMode = AgreementCollectionMode.AutoPay, BillFrom = new DateOnly(2026, 12, 1) }));
        var (all, withoutMoney) = await kit.RunAsync(async services =>
        {
            var amendments = services.GetRequiredService<IAgreementAmendmentService>();
            var amendment = Assert.Single(await amendments.ListAsync(agreement.ItemId, TestContext.Current.CancellationToken));

            return (await amendments.DescribeAsync(amendment, includeMoney: true, TestContext.Current.CancellationToken), await amendments.DescribeAsync(amendment, includeMoney: false, TestContext.Current.CancellationToken));
        });

        // Assert (neither is an amount, so everyone who sees the amendment reads both)
        Assert.Equal(["Collected: by hand → automatically", $"Billed from: not set → {new DateOnly(2026, 12, 1):d}"], all);
        Assert.Equal(all, withoutMoney);
    }

    [Fact]
    public async Task AMilestoneThatCantBeReleasedJustNow_IsReleasedOnTheNextRun()
    {
        // Arrange (the invoice waits for approval, is sent back and deleted; then the agreement is busy)
        var busy = new BusyMilestones();
        await using var kit = await CreateAsync(configure: services => services.AddScoped<IAgreementMilestoneService>(provider =>
        {
            busy.Inner = provider.GetRequiredService<AgreementCommandService>();

            return busy;
        }));
        await kit.SetApprovalAsync(50m);
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.Kind = AgreementKinds.FixedPrice;
            item.Milestones = [new AgreementMilestone { Id = "design", Name = "Design", Amount = 1500m, DueDate = new DateOnly(2026, 11, 10) }];
        });
        var draft = Assert.Single(await kit.InvoicesAsync());
        await kit.Harness.RunAsync(commands => commands.RejectAsync(draft.ItemId, "sam", "Wrong", TestContext.Current.CancellationToken));
        await kit.DeleteInvoiceAsync(draft.ItemId);

        // Act
        busy.IsBusy = true;
        await kit.SyncAsync(agreement.ItemId);
        var waiting = (await kit.FindAsync(agreement.ItemId)).MilestonesToRelease.Count;
        busy.IsBusy = false;
        await kit.SyncAsync(agreement.ItemId);
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        var again = Assert.Single(await kit.InvoicesAsync());
        var milestone = Assert.Single((await kit.FindAgreementAsync(agreement.ItemId)).Milestones);
        Assert.Equal(1, waiting);
        Assert.Empty((await kit.FindAsync(agreement.ItemId)).MilestonesToRelease);
        Assert.Equal((MilestoneStatus.Billed, again.ItemId), (milestone.Status, milestone.BillableItemId));
    }

    // With hours and no rate, what goes past them is on no invoice: the card says so. A rate bills the periods from the day
    // it takes effect, so whoever wants an earlier one billed has it take effect earlier.
    [Theory]
    [InlineData(null, 0, 150, 2)]
    [InlineData("2026-12-02", 0, 150, 2)]
    [InlineData("2026-12-01", 120, 90, 1)]
    [InlineData("2026-11-01", 300, 0, 0)]
    public async Task HoursPastTheAllowance_WithoutARate_AreShown_AndBilledOnlyFromTheDayOneTakesEffect(string from, int billed, int minutesLeft, int periodsLeft)
    {
        // Arrange (an hour and a half too many in November, and one in December; no currency either: hours alone need none)
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.Currency = null;
            item.Entitlements = [Hours()];
            item.Entitlements[0].OverageRate = null;
        });
        kit.Usage.Add((agreement.ItemId, new DateTime(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc), 690));
        kit.Usage.Add((agreement.ItemId, new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc), 660));
        await RunOnAsync(kit, agreement.ItemId, new DateOnly(2026, 12, 4));
        await RunOnAsync(kit, agreement.ItemId, new DateOnly(2027, 1, 4));
        var unbilled = await kit.InvoicesAsync();
        var shown = Assert.Single((await kit.FindAsync(agreement.ItemId)).Skipped);

        // Act
        await kit.AmendAsync(
            agreement.ItemId,
            item =>
            {
                item.Currency = "USD";
                item.Entitlements[0].OverageRate = 120m;
            },
            from is null ? null : DateOnly.Parse(from, System.Globalization.CultureInfo.InvariantCulture));
        await kit.SyncAsync(agreement.ItemId);
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        var left = (await kit.FindAsync(agreement.ItemId)).Skipped;
        Assert.Empty(unbilled);
        Assert.Equal(
            ("Support hours", AgreementBillingSkipReason.NoOverageRate, 2.5m, 2, new DateOnly(2026, 12, 31)),
            (shown.Description, shown.Reason, shown.Hours, shown.Count, shown.LastDueDate));
        Assert.Equal(billed, (await kit.InvoicesAsync()).Sum(invoice => invoice.Totals.Total));
        Assert.Equal((minutesLeft / 60m, periodsLeft), (left.Sum(skipped => skipped.Hours ?? 0), left.Sum(skipped => skipped.Count)));
        Assert.All(left, skipped => Assert.Equal(AgreementBillingSkipReason.NoOverageRate, skipped.Reason));
    }

    // The month that runs keeps the rate it had on its first day, however it is changed; the next one has the new rate.
    [Theory]
    [InlineData(-1, 120, null, 0, 120)]
    [InlineData(-1, 120, "2026-11-01", 180, 120)]
    [InlineData(-1, 0, null, 0, 0)]
    [InlineData(120, 200, null, 180, 200)]
    [InlineData(120, 200, "2026-11-02", 180, 200)]
    [InlineData(120, 200, "2026-11-01", 300, 200)]
    [InlineData(120, -1, null, 180, 0)]
    [InlineData(120, -1, "2026-11-01", 0, 0)]
    [InlineData(120, 0, null, 180, 0)]
    [InlineData(0, 120, null, 0, 120)]
    public async Task ARateChangedDuringAMonth_GoesForTheNextOne_UnlessItIsBackdated(int was, int becomes, string from, int november, int december)
    {
        // Arrange (today is the 13th; an hour and a half too many in November, and one in December; -1 is no rate)
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.Entitlements = [Hours()];
            item.Entitlements[0].OverageRate = was < 0 ? null : was;
        });
        kit.Usage.Add((agreement.ItemId, new DateTime(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc), 690));
        kit.Usage.Add((agreement.ItemId, new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc), 660));

        // Act
        await kit.AmendAsync(
            agreement.ItemId,
            item => item.Entitlements[0].OverageRate = becomes < 0 ? null : becomes,
            from is null ? null : DateOnly.Parse(from, System.Globalization.CultureInfo.InvariantCulture));
        await RunOnAsync(kit, agreement.ItemId, new DateOnly(2026, 12, 4));
        var first = (await kit.InvoicesAsync()).Sum(invoice => invoice.Totals.Total);
        await RunOnAsync(kit, agreement.ItemId, new DateOnly(2027, 1, 4));

        // Assert
        Assert.Equal(november, first);
        Assert.Equal(november + december, (await kit.InvoicesAsync()).Sum(invoice => invoice.Totals.Total));
    }

    // Hours that are new have the rate they came with from their first day, in the month they are added too.
    [Fact]
    public async Task HoursAddedDuringAMonth_HaveTheirRateFromTheStart()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync();
        kit.Usage.Add((agreement.ItemId, new DateTime(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc), 690));

        // Act
        await kit.AmendAsync(agreement.ItemId, item => item.Entitlements = [Hours()]);
        await RunOnAsync(kit, agreement.ItemId, new DateOnly(2026, 12, 4));

        // Assert
        Assert.Equal(180m, Assert.Single(await kit.InvoicesAsync()).Totals.Total);
    }

    // The rate was entered first, from that day on; a change that only says from when has it go for the periods before.
    [Fact]
    public async Task ARateThatIsSaidToGoFromAnEarlierDay_BillsThePeriodsSince()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.Entitlements = [Hours()];
            item.Entitlements[0].OverageRate = null;
        });
        kit.Usage.Add((agreement.ItemId, new DateTime(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc), 690));
        await RunOnAsync(kit, agreement.ItemId, new DateOnly(2026, 12, 4));
        await kit.ChangeAsync(agreement.ItemId, item => item.Entitlements[0].OverageRate = 120m);
        await kit.SyncAsync(agreement.ItemId);
        var before = (await kit.InvoicesAsync()).Count;

        // Act
        await kit.AmendAsync(agreement.ItemId, _ => { }, new DateOnly(2026, 11, 1));
        await kit.SyncAsync(agreement.ItemId);
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        Assert.Equal(0, before);
        Assert.Equal(180m, Assert.Single(await kit.InvoicesAsync()).Totals.Total);
        Assert.Empty((await kit.FindAsync(agreement.ItemId)).Skipped);
    }

    // Zero is a rate: the hours are free, whatever the rate becomes later.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnOverageRateOfZero_IsFree_NotMissing(bool isSetLater)
    {
        // Arrange (November goes past the hours, and is closed at zero, or without a rate)
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.Entitlements = [Hours()];
            item.Entitlements[0].OverageRate = isSetLater ? null : 0m;
        });
        kit.Usage.Add((agreement.ItemId, new DateTime(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc), 690));
        await RunOnAsync(kit, agreement.ItemId, new DateOnly(2026, 12, 4));
        var before = (await kit.FindAsync(agreement.ItemId)).Skipped.Count;

        if (isSetLater)
        {
            await kit.AmendAsync(agreement.ItemId, item => item.Entitlements[0].OverageRate = 0m, new DateOnly(2026, 11, 1));
            await kit.SyncAsync(agreement.ItemId);
        }

        // Act
        await kit.AmendAsync(agreement.ItemId, item => item.Entitlements[0].OverageRate = 120m, new DateOnly(2026, 12, 1));
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        Assert.Equal(isSetLater ? 1 : 0, before);
        Assert.Empty((await kit.FindAsync(agreement.ItemId)).Skipped);
        Assert.Empty(await kit.InvoicesAsync());
    }

    [Fact]
    public async Task HoursPastTheAllowance_BeforeTheFirstDayBilled_AreShown_AndARateBillsOnlyTheRest()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.StartDate = new DateOnly(2026, 10, 1);
            item.Entitlements = [Hours()];
            item.Entitlements[0].OverageRate = null;
            item.Put(new AgreementBillingTerms { BillFrom = new DateOnly(2026, 11, 1) });
        });
        await kit.ChangeAsync(agreement.ItemId, item => item.ClosedPeriods =
        [
            Closed(agreement.ItemId, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), 60, rate: null),
            Closed(agreement.ItemId, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), 90, rate: null),
        ]);
        await kit.SyncAsync(agreement.ItemId);
        var before = (await kit.FindAsync(agreement.ItemId)).Skipped;

        // Act
        await kit.AmendAsync(agreement.ItemId, item => item.Entitlements[0].OverageRate = 100m, new DateOnly(2026, 10, 1));
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        Assert.Equal(
            [(AgreementBillingSkipReason.BeforeBillFrom, 1m), (AgreementBillingSkipReason.NoOverageRate, 1.5m)],
            before.OrderBy(skipped => skipped.Reason).Select(skipped => (skipped.Reason, skipped.Hours.Value)));
        Assert.Equal(150m, Assert.Single(await kit.InvoicesAsync()).Totals.Total);
        Assert.Equal(AgreementBillingSkipReason.BeforeBillFrom, Assert.Single((await kit.FindAsync(agreement.ItemId)).Skipped).Reason);
    }

    // Hours of a period that ended before the site had the agreement are never billed, and the agreement says so: neither an
    // overage rate nor an earlier first day billed changes that. Free hours aren't owed, so they aren't shown.
    [Theory]
    [InlineData(null, true)]
    [InlineData(120, true)]
    [InlineData(0, false)]
    public async Task HoursPastTheAllowance_OfAPeriodBeforeTheAgreementWasKept_AreShownAndNeverBilled(int? rate, bool shown)
    {
        // Arrange: the history starts before the first day billed, as it does when an agreement moves from another system.
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.StartDate = new DateOnly(2026, 10, 1);
            item.Entitlements = [Hours()];
            item.Entitlements[0].OverageRate = null;
            item.Put(new AgreementBillingTerms { BillFrom = new DateOnly(2026, 11, 1) });
        });
        await kit.ChangeAsync(agreement.ItemId, item => item.ClosedPeriods =
        [
            Closed(agreement.ItemId, new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 30), 60, rate, isHistory: true),
            Closed(agreement.ItemId, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), 90, rate, isHistory: true),
        ]);

        // Act
        await kit.SyncAsync(agreement.ItemId);
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        var skipped = (await kit.FindAsync(agreement.ItemId)).Skipped;
        Assert.Empty(await kit.InvoicesAsync());

        if (!shown)
        {
            Assert.Empty(skipped);

            return;
        }

        var history = Assert.Single(skipped);
        Assert.Equal(
            ("Support hours", AgreementBillingSkipReason.History, 2.5m, 2, new DateOnly(2026, 10, 31)),
            (history.Description, history.Reason, history.Hours, history.Count, history.LastDueDate));
    }

    // Closes the periods that are over, tells of it, and runs the billing twice.
    private static async Task RunOnAsync(AgreementBillingKit kit, string agreementId, DateOnly day)
    {
        kit.Now = day.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc);
        await kit.RunLifecycleAsync();
        await kit.RunLifecycleAsync();
        await kit.TellAsync();
        await kit.SyncAsync(agreementId);
        await kit.SyncDueAsync();
    }

    private static AgreementEntitlement Hours()
        => new() { Id = "h", Name = "Support hours", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month, OverageRate = 120m };

    private sealed class BusyMilestones : IAgreementMilestoneService
    {
        public AgreementCommandService Inner { get; set; }

        public bool IsBusy { get; set; }

        public Task<AgreementCommandResult> MarkAsync(string agreementId, string milestoneId, MilestoneStatus status, string billableItemId = null, CancellationToken cancellationToken = default)
            => IsBusy ? Busy() : Inner.MarkAsync(agreementId, milestoneId, status, billableItemId, cancellationToken);

        public Task<AgreementCommandResult> ReleaseAsync(string agreementId, string milestoneId, string billableItemId, CancellationToken cancellationToken = default)
            => IsBusy ? Busy() : Inner.ReleaseAsync(agreementId, milestoneId, billableItemId, cancellationToken);

        public Task<AgreementCommandResult> ReopenAsync(string agreementId, string milestoneId, CancellationToken cancellationToken = default)
            => IsBusy ? Busy() : Inner.ReopenAsync(agreementId, milestoneId, cancellationToken);

        private static Task<AgreementCommandResult> Busy()
            => Task.FromResult(new AgreementCommandResult { CanRetry = true }.Fail("The agreement was changed at the same time."));
    }
}
