using System.Globalization;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using YesSql;
using ISession = YesSql.ISession;

using static CrestApps.OrchardCore.Tests.Agreements.AgreementPeriodsTests;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// Each entry of usage counts once, whatever is done to it after its period closed: a closed period keeps what it counted
/// per entry. What is logged late for an agreement that ended counts in its renewal, or is recorded as an adjustment.
/// </summary>
public sealed class AgreementLateWorkTests
{
    [Theory]
    [InlineData(300, 0)]
    [InlineData(420, 120)]
    [InlineData(240, 0)]
    public async Task WorkDoneAgain_InALaterPeriod_CountsOnlyWhatWasAdded(double minutesAgain, double expected)
    {
        // Arrange: a work order of five hours, completed in November, whose period closed with it.
        var workOrder = new AgreementUsage { Source = "WorkOrders", EntryId = "w1", SourceRef = "WorkOrder:w1", StartUtc = At(11, 10), Minutes = 300 };
        await using var kit = await CreateKitAsync(workOrder);
        var agreement = await CreateAsync(kit);
        kit.Now = At(12, 4);
        await kit.RunLifecycleAsync();

        // Act: it is opened and completed again in December.
        workOrder.StartUtc = At(12, 8);
        workOrder.Minutes = minutesAgain;
        var november = await PeriodAsync(kit, agreement.ItemId, new DateOnly(2026, 11, 30));
        var december = await PeriodAsync(kit, agreement.ItemId, new DateOnly(2026, 12, 9));

        // Assert
        Assert.Equal((300m, (decimal)expected), (november.Used, december.Used));
    }

    [Fact]
    public async Task ARemovedEntry_DoesNotHideOneLoggedLate()
    {
        // Arrange: two hours on 10 November, closed.
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var agreement = await CreateAsync(kit);
        kit.Usage.Add((agreement.ItemId, At(11, 10), 120));
        kit.Now = At(12, 4);
        await kit.RunLifecycleAsync();

        // Act: they are deleted, and two hours of 20 November are logged late.
        kit.Usage.Clear();
        kit.Usage.Add((agreement.ItemId, At(11, 20), 120));
        var december = await PeriodAsync(kit, agreement.ItemId, new DateOnly(2026, 12, 9));

        // Assert
        Assert.Equal((120m, new DateOnly(2026, 11, 1)), (december.Used, Assert.Single(december.Entries).LateForPeriod));
    }

    [Fact]
    public async Task APeriodClosedWithoutItsEntries_ComparesItsTotal()
    {
        // Arrange: a period closed before closed periods kept their entries.
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var agreement = await CreateAsync(kit);
        kit.Usage.Add((agreement.ItemId, At(11, 10), 120));
        kit.Now = At(12, 4);
        await kit.RunLifecycleAsync();
        var kept = (await FindAsync(kit, agreement.ItemId)).ClosedPeriods.Single(period => period.Start == new DateOnly(2026, 11, 1)).Counted;
        await kit.Harness.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();
            var stored = await session.Query<Agreement, AgreementIndex>(index => index.ItemId == agreement.ItemId, collection: AgreementsConstants.CollectionName).FirstOrDefaultAsync(TestContext.Current.CancellationToken);
            stored.ClosedPeriods.ForEach(period => period.Counted = null);
            await session.SaveAsync(stored, collection: AgreementsConstants.CollectionName, cancellationToken: TestContext.Current.CancellationToken);
        });

        // Act
        var unchanged = await PeriodAsync(kit, agreement.ItemId, new DateOnly(2026, 12, 9));
        kit.Usage.Add((agreement.ItemId, At(11, 20), 60));
        var late = await PeriodAsync(kit, agreement.ItemId, new DateOnly(2026, 12, 9));

        // Assert
        Assert.Equal(120m, Assert.Single(kept).Amount);
        Assert.Equal((0m, 60m), (unchanged.Used, late.Used));
    }

    [Fact]
    public async Task LateWorkOfAnAgreementThatEnded_IsRecordedOnce_AndTold()
    {
        // Arrange: ten hours in November, the agreement's only month, closed unused.
        var (observer, told) = Listen();
        await using var kit = await AgreementsTests.Kit.CreateAsync(services => services.AddSingleton(observer));
        var agreement = await CreateNovemberAsync(kit);
        kit.Now = At(12, 4);
        await kit.RunLifecycleAsync();

        // Act: twelve hours are logged late, and another one a day after.
        kit.Usage.Add((agreement.ItemId, At(11, 28), 720));
        kit.Now = At(12, 5);
        await kit.RunLifecycleAsync();
        await kit.RunLifecycleAsync();
        kit.Usage.Add((agreement.ItemId, At(11, 29), 60));
        kit.Now = At(12, 6);
        await kit.RunLifecycleAsync();
        await kit.RunLifecycleAsync();
        var stored = await FindAsync(kit, agreement.ItemId);

        // Assert: what the month had left covers the first ten; the closed period stays as it was.
        var periodId = $"{agreement.ItemId}:h:2026-11-01";
        Assert.Equal([$"{periodId}:late:1", $"{periodId}:late:2"], told.Select(adjustment => adjustment.Id));
        Assert.Equal((720m, 600m, 120m, 150m), (told[0].Amount, told[0].Covered, told[0].Overage, told[0].OverageRate));
        Assert.Equal((60m, 0m, 60m), (told[1].Amount, told[1].Covered, told[1].Overage));
        Assert.Equal(told.Select(adjustment => adjustment.Id), stored.LateAdjustments.Select(adjustment => adjustment.Id));
        Assert.Equal(0m, Assert.Single(stored.ClosedPeriods).Used);

        // Late work is watched for ninety days.
        kit.Now = new DateTime(2027, 3, 2, 12, 0, 0, DateTimeKind.Utc);
        kit.Usage.Add((agreement.ItemId, At(11, 30), 60));
        await kit.RunLifecycleAsync();
        Assert.Equal(2, told.Count);
        Assert.Null((await FindAsync(kit, agreement.ItemId)).LateWorkUntil);
    }

    [Fact]
    public async Task LateWorkOfARenewedAgreement_CountsInTheRenewalsFirstPeriod()
    {
        // Arrange: November closed with five hours, and the renewal runs since 1 December.
        var (observer, told) = Listen();
        await using var kit = await AgreementsTests.Kit.CreateAsync(services => services.AddSingleton(observer));
        var agreement = await CreateNovemberAsync(kit, renewalMonths: 12);
        kit.Usage.Add((agreement.ItemId, At(11, 10), 300));
        var renewed = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewAsync(agreement.ItemId, cancellationToken: TestContext.Current.CancellationToken));
        kit.Now = At(12, 4);
        await kit.RunLifecycleAsync();

        // Act
        kit.Usage.Add((agreement.ItemId, At(11, 28), 120));
        await kit.RunLifecycleAsync();
        var december = await PeriodAsync(kit, renewed.Created.ItemId, new DateOnly(2026, 12, 5));
        kit.Now = new DateTime(2027, 1, 4, 12, 0, 0, DateTimeKind.Utc);
        await kit.RunLifecycleAsync();
        var january = await PeriodAsync(kit, renewed.Created.ItemId, new DateOnly(2027, 1, 4));
        var renewal = await FindAsync(kit, renewed.Created.ItemId);

        // Assert
        Assert.True(renewed.Succeeded, string.Join(" ", renewed.Errors));
        Assert.Empty(told);
        Assert.Equal((120m, new DateOnly(2026, 11, 1)), (december.Used, Assert.Single(december.Entries).LateForPeriod));
        var late = Assert.Single(Assert.Single(renewal.ClosedPeriods).LateUsage);
        Assert.Equal(($"{agreement.ItemId}:h:2026-11-01", 120m), (late.PeriodId, late.Amount));
        Assert.Equal(0m, january.Used);
    }

    [Theory]
    [InlineData(0, 15, 45)]
    [InlineData(30, 50, 65)]
    public async Task AnEntrySplitAfterItsPeriodClosed_IsNotCountedAgain(int roundingMinutes, double first, double second)
    {
        // Arrange: two hours on 10 November, closed.
        var log = new TicketLog();
        await using var kit = await log.CreateKitAsync();
        var agreement = await CreateMonthlyAsync(kit, roundingMinutes);
        log.Add(agreement.ItemId, "e1", "Ticket:t1", At(11, 10), 120);
        kit.Now = At(12, 4);
        await kit.RunLifecycleAsync();

        // Act: a break is added in it, which leaves two pieces of the same entry.
        log.Entries.Clear();
        log.Add(agreement.ItemId, "e1", "Ticket:t1", At(11, 10), first);
        log.Add(agreement.ItemId, "e1", "Ticket:t1", At(11, 10).AddMinutes(120 - second), second);
        var december = await PeriodAsync(kit, agreement.ItemId, new DateOnly(2026, 12, 9));

        // Assert
        Assert.Equal(0m, december.Used);
    }

    [Theory]
    [InlineData("ana", "ana", "Ticket:t1", "2026-11-10", 120, 0)]
    [InlineData("ana", "ana", "Ticket:t1", "2026-11-10", 150, 30)]
    [InlineData("ana", "ana", "Ticket:t1", "2026-11-10", 60, 0)]
    [InlineData("ana", "ben", "Ticket:t1", "2026-11-10", 120, 120)]
    [InlineData("ana", "ana", "Ticket:t1", "2026-11-11", 120, 120)]
    [InlineData("ana", "ana", "Ticket:t1", "2026-12-03", 120, 120)]
    [InlineData("ana", "ana", "Ticket:t2", "2026-11-10", 120, 120)]
    [InlineData(null, "ana", "Ticket:t1", "2026-11-10", 120, 120)]
    [InlineData("ana", null, "Ticket:t1", "2026-11-10", 120, 120)]
    public async Task AnEntryDeletedAndTypedInAgain_TakesOverWhatWasCounted_OnlyForTheSamePersonAndDay(string by, string againBy, string sourceRef, string day, double minutes, double expected)
    {
        // Arrange: two hours on 10 November, closed.
        var log = new TicketLog();
        await using var kit = await log.CreateKitAsync();
        var agreement = await CreateMonthlyAsync(kit);
        log.Add(agreement.ItemId, "e1", "Ticket:t1", At(11, 10), 120, by);
        kit.Now = At(12, 4);
        await kit.RunLifecycleAsync();

        // Act
        log.Entries.Clear();
        log.Add(agreement.ItemId, "e2", sourceRef, DateTime.SpecifyKind(DateTime.Parse(day, CultureInfo.InvariantCulture).AddHours(9), DateTimeKind.Utc), minutes, againBy);
        var december = await PeriodAsync(kit, agreement.ItemId, new DateOnly(2026, 12, 9));

        // Assert
        Assert.Equal((decimal)expected, december.Used);
    }

    [Theory]
    [InlineData(20, 0)]
    [InlineData(29, 120)]
    public async Task TheDayOfWorkTypedInAgain_IsTheAgreementsOwn(int hoursAfter, double expected)
    {
        // Arrange: two hours that start at 20:00 on 10 November in New York, which is 11 November in UTC.
        var log = new TicketLog();
        await using var kit = await log.CreateKitAsync();
        var agreement = await kit.CreateAsync(item =>
        {
            Fill(item);
            item.TimeZoneId = "America/New_York";
        });
        log.Add(agreement.ItemId, "e1", "Ticket:t1", new DateTime(2026, 11, 11, 1, 0, 0, DateTimeKind.Utc), 120);
        kit.Now = At(12, 4);
        await kit.RunLifecycleAsync();

        // Act: typed in again from 15:00 of that day, or from midnight after it.
        log.Entries.Clear();
        log.Add(agreement.ItemId, "e2", "Ticket:t1", new DateTime(2026, 11, 10, 0, 0, 0, DateTimeKind.Utc).AddHours(hoursAfter), 120);
        var december = await PeriodAsync(kit, agreement.ItemId, new DateOnly(2026, 12, 9));

        // Assert
        Assert.Equal((decimal)expected, december.Used);
    }

    [Fact]
    public async Task APieceSplitBeforeItsPeriodCloses_AddsNothing()
    {
        // Arrange: an hour on 10 November, rounded to a quarter, that a break split into 31 and 29 minutes.
        var log = new TicketLog();
        await using var kit = await log.CreateKitAsync();
        var agreement = await CreateMonthlyAsync(kit, roundingMinutes: 15);
        log.Add(agreement.ItemId, "e1", "Ticket:t1", At(11, 10), 31);
        log.Add(agreement.ItemId, "e1", "Ticket:t1", At(11, 10).AddMinutes(41), 29);
        log.Add(agreement.ItemId, "e2", "Ticket:t1", At(11, 12), 31);

        // Act
        var open = await PeriodAsync(kit, agreement.ItemId, new DateOnly(2026, 11, 30));
        kit.Now = At(12, 4);
        await kit.RunLifecycleAsync();
        var closed = await PeriodAsync(kit, agreement.ItemId, new DateOnly(2026, 11, 30));
        var december = await PeriodAsync(kit, agreement.ItemId, new DateOnly(2026, 12, 9));

        // Assert: another entry is rounded by itself.
        Assert.Equal((105m, 105m, 0m), (open.Used, closed.Used, december.Used));
        Assert.Equal([45m, 15m, 45m], open.Entries.Select(entry => entry.Counted));
        Assert.Equal([45m, 15m, 45m], closed.Entries.Select(entry => entry.Counted));
    }

    [Fact]
    public async Task HoursWithoutEntitlements_RoundThePiecesOfAnEntryTogetherToo()
    {
        // Arrange
        var provider = new Mock<IAgreementUsageProvider>();
        provider.SetupGet(value => value.Name).Returns("Tickets");
        provider.Setup(value => value.ListAsync(It.IsAny<Agreement>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new AgreementUsage { Source = "Tickets", EntryId = "e1", StartUtc = At(11, 10).AddMinutes(41), Minutes = 29 },
            new AgreementUsage { Source = "Tickets", EntryId = "e1", StartUtc = At(11, 10), Minutes = 31 },
        ]);
        var agreement = new Agreement { ItemId = "a1", Status = AgreementStatus.Active, StartDate = new DateOnly(2026, 11, 1), Hours = new AgreementHours { Kind = AgreementHoursKind.MonthlyAllowance, Hours = 10, RoundingMinutes = 15 } };

        // Act
        var balance = await AgreementBalanceService.ComputeHoursAsync(agreement, new DateOnly(2026, 11, 20), At(11, 20), [provider.Object], NullLogger.Instance, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(60d, balance.UsedMinutes);
    }

    [Fact]
    public async Task WhatADeletedEntryCounted_IsUsedUpOnce_AcrossPeriods()
    {
        // Arrange: two hours of November, deleted after it closed and typed in again before December closes too.
        var log = new TicketLog();
        await using var kit = await log.CreateKitAsync();
        var agreement = await CreateMonthlyAsync(kit);
        log.Add(agreement.ItemId, "e1", "Ticket:t1", At(11, 10), 120);
        kit.Now = At(12, 4);
        await kit.RunLifecycleAsync();
        log.Entries.Clear();
        log.Add(agreement.ItemId, "e2", "Ticket:t1", At(11, 10).AddHours(3), 120);
        log.Add(agreement.ItemId, "e3", "Ticket:t2", At(12, 3), 30);
        kit.Now = At(1, 4, 2027);
        await kit.RunLifecycleAsync();

        // Act: more work of the same person on the same ticket and day.
        log.Add(agreement.ItemId, "e4", "Ticket:t1", At(11, 10).AddHours(6), 60);
        var december = await PeriodAsync(kit, agreement.ItemId, new DateOnly(2026, 12, 31));
        var january = await PeriodAsync(kit, agreement.ItemId, new DateOnly(2027, 1, 4));
        var closed = (await FindAsync(kit, agreement.ItemId)).ClosedPeriods.Single(period => period.Start == new DateOnly(2026, 12, 1));

        // Assert: what a period counted per entry still adds up to what it used.
        Assert.Equal((30m, 60m), (december.Used, january.Used));
        Assert.Equal(closed.Used, closed.Counted.Sum(entry => entry.Amount));
    }

    [Fact]
    public async Task ASplitEntry_WithAPieceTypedInAgain_ThroughARenewal_CountsOnce()
    {
        // Arrange: two hours on 10 November, of an agreement to 31 December. November closes on 4 December.
        var log = new TicketLog();
        await using var kit = await log.CreateKitAsync();
        var agreement = await kit.CreateAsync(item =>
        {
            Fill(item);
            item.EndDate = new DateOnly(2026, 12, 31);
            item.RenewalPolicy = new AgreementRenewalPolicy { TermMonths = 12 };
        });
        log.Add(agreement.ItemId, "e1", "Ticket:t1", At(11, 10), 120);
        kit.Now = At(12, 4);
        await kit.RunLifecycleAsync();

        // Act: a break of thirty minutes splits it, the second piece is deleted and typed in again, December closes and the
        // agreement is renewed.
        log.Entries.Clear();
        log.Add(agreement.ItemId, "e1", "Ticket:t1", At(11, 10), 45);
        log.Add(agreement.ItemId, "e2", "Ticket:t1", At(11, 10).AddMinutes(75), 45);
        var renewed = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewAsync(agreement.ItemId, cancellationToken: TestContext.Current.CancellationToken));
        kit.Now = At(1, 4, 2027);
        await kit.RunLifecycleAsync();
        var january = await PeriodAsync(kit, renewed.Created.ItemId, new DateOnly(2027, 1, 4));
        kit.Now = At(2, 4, 2027);
        await kit.RunLifecycleAsync();
        var old = await FindAsync(kit, agreement.ItemId);
        var renewal = await FindAsync(kit, renewed.Created.ItemId);

        // Assert
        Assert.True(renewed.Succeeded, string.Join(" ", renewed.Errors));
        Assert.Equal([120m, 0m], old.ClosedPeriods.Where(period => period.Start >= new DateOnly(2026, 11, 1)).OrderBy(period => period.Start).Select(period => period.Used));
        Assert.Equal((0m, 0m), (january.Used, Assert.Single(renewal.ClosedPeriods).Used));
        Assert.Empty(old.LateAdjustments ?? []);
    }

    [Fact]
    public async Task APeriodThatClosedMoreThanAYearAgo_KeepsItsTotals_AndNotItsEntries()
    {
        // Arrange: two hours in November 2026, and a work order of it that is completed again in December 2027.
        var log = new TicketLog();
        await using var kit = await log.CreateKitAsync();
        var agreement = await CreateMonthlyAsync(kit);
        log.Add(agreement.ItemId, "e1", "Ticket:t1", At(11, 10), 120);
        log.Add(agreement.ItemId, "w1", "WorkOrder:w1", At(11, 11), 60);
        kit.Now = At(12, 4);
        await kit.RunLifecycleAsync();

        // Act
        log.Entries.RemoveAt(1);
        log.Add(agreement.ItemId, "w1", "WorkOrder:w1", At(11, 20, 2027), 60);
        log.Add(agreement.ItemId, "e2", "Ticket:t2", At(12, 10), 30);
        kit.Now = At(2, 4, 2028);
        await kit.RunLifecycleAsync();
        var stored = await FindAsync(kit, agreement.ItemId);
        var november = stored.ClosedPeriods.Single(period => period.Start == new DateOnly(2026, 11, 1));
        var read = await PeriodAsync(kit, agreement.ItemId, new DateOnly(2026, 11, 30));
        var january = await PeriodAsync(kit, agreement.ItemId, new DateOnly(2028, 1, 4));

        // Assert: only the entry that counts in a later period now is kept, so it isn't counted again.
        Assert.Equal((180m, 180m, 0m), (november.Used, read.Used, january.Used));
        Assert.Equal("w1", Assert.Single(november.Counted).EntryId);
        Assert.Equal(0m, stored.ClosedPeriods.Single(period => period.Start == new DateOnly(2027, 11, 1)).Used);
        Assert.Null(stored.ClosedPeriods.Single(period => period.Start == new DateOnly(2026, 12, 1)).Counted);
    }

    [Fact]
    public async Task LateWorkOfABlockOfTwoYears_IsRecorded()
    {
        // Arrange: a block of ten hours over two years, closed.
        var log = new TicketLog();
        await using var kit = await log.CreateKitAsync();
        var agreement = await kit.CreateAsync(item =>
        {
            Fill(item);
            item.StartDate = new DateOnly(2024, 12, 1);
            item.EndDate = new DateOnly(2026, 11, 30);
            item.Entitlements[0].Period = EntitlementPeriod.Term;
        });
        kit.Now = At(12, 4);
        await kit.RunLifecycleAsync();

        // Act
        log.Add(agreement.ItemId, "e1", "Ticket:t1", At(11, 20), 60);
        await kit.RunLifecycleAsync();

        // Assert
        Assert.Equal(60m, Assert.Single((await FindAsync(kit, agreement.ItemId)).LateAdjustments ?? []).Amount);
    }

    [Fact]
    public async Task LateWorkOfAnEntitlementTheRenewalRemoved_IsRecorded()
    {
        // Arrange: November closed, and the renewal, whose first month closed too, gives incidents instead of hours since.
        var log = new TicketLog();
        await using var kit = await log.CreateKitAsync();
        var agreement = await CreateNovemberAsync(kit, renewalMonths: 12);
        var renewed = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewAsync(agreement.ItemId, cancellationToken: TestContext.Current.CancellationToken));
        kit.Now = At(12, 4);
        await kit.RunLifecycleAsync();
        kit.Now = At(1, 4, 2027);
        await kit.RunLifecycleAsync();
        await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var renewal = await manager.FindByIdAsync(renewed.Created.ItemId, TestContext.Current.CancellationToken);
            renewal.Entitlements = [new AgreementEntitlement { Id = "i", Kind = EntitlementKind.Incidents, Amount = 5, Period = EntitlementPeriod.Month, From = new DateOnly(2027, 1, 1) }];
            await manager.UpdateAsync(renewal, cancellationToken: TestContext.Current.CancellationToken);
        });

        // Act
        log.Add(agreement.ItemId, "e1", "Ticket:t1", At(11, 20), 60);
        await kit.RunLifecycleAsync();

        // Assert
        Assert.Equal(60m, Assert.Single((await FindAsync(kit, agreement.ItemId)).LateAdjustments ?? []).Amount);
    }

    [Fact]
    public async Task ASuspendedAgreementPastItsEnd_IsSettled_AndStaysSuspended()
    {
        // Arrange
        var log = new TicketLog();
        await using var kit = await log.CreateKitAsync();
        var agreement = await CreateNovemberAsync(kit);
        await ApplyAsync(kit, agreement.ItemId, AgreementAction.Suspend);
        kit.Now = At(12, 4);
        await kit.RunLifecycleAsync();

        // Act: work of November is logged late.
        log.Add(agreement.ItemId, "e1", "Ticket:t1", At(11, 10), 60);
        kit.Now = At(12, 5);
        await kit.RunLifecycleAsync();
        var settled = await FindAsync(kit, agreement.ItemId);

        // It is extended and goes on.
        await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementAmendmentService>().AmendAsync(agreement.ItemId, item => item.EndDate = new DateOnly(2026, 12, 31), "Extended", null, TestContext.Current.CancellationToken));
        await ApplyAsync(kit, agreement.ItemId, AgreementAction.Resume);
        var resumed = await FindAsync(kit, agreement.ItemId);

        // Assert
        Assert.Equal((AgreementStatus.Paused, true, new DateOnly(2027, 2, 28)), (settled.Status, settled.PeriodsSettled, settled.LateWorkUntil));
        Assert.Equal(60m, Assert.Single(settled.LateAdjustments ?? []).Amount);
        Assert.Equal((AgreementStatus.Active, false, null), (resumed.Status, resumed.PeriodsSettled, resumed.LateWorkUntil));
    }

    private static void Fill(Agreement item)
    {
        item.Name = "Support";
        item.Status = AgreementStatus.Active;
        item.StartDate = new DateOnly(2026, 9, 1);
        item.Entitlements = [new AgreementEntitlement { Id = "h", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month, OverageRate = 150m }];
    }

    private static Task<Agreement> CreateMonthlyAsync(AgreementsTests.Kit kit, int roundingMinutes = 0)
        => kit.CreateAsync(item =>
        {
            Fill(item);
            item.Hours = new AgreementHours { Kind = AgreementHoursKind.None, RoundingMinutes = roundingMinutes };
        });

    // The time logged on tickets, with its ids and the agreement each entry is charged to.
    private sealed class TicketLog
    {
        public List<(string AgreementId, AgreementUsage Usage)> Entries { get; } = [];

        public void Add(string agreementId, string entryId, string sourceRef, DateTime startUtc, double minutes, string userId = "ana")
            => Entries.Add((agreementId, new AgreementUsage { Source = "Tickets", EntryId = entryId, SourceRef = sourceRef, UserId = userId, StartUtc = startUtc, Minutes = minutes }));

        public Task<AgreementsTests.Kit> CreateKitAsync()
        {
            var provider = new Mock<IAgreementUsageProvider>();
            provider.SetupGet(value => value.Name).Returns("Tickets");
            provider.Setup(value => value.ListAsync(It.IsAny<Agreement>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Agreement agreement, DateTime from, DateTime to, CancellationToken _) =>
                    Entries.Where(entry => entry.AgreementId == agreement.ItemId && entry.Usage.StartUtc >= from && entry.Usage.StartUtc < to)
                        .Select(entry => new AgreementUsage { Source = entry.Usage.Source, EntryId = entry.Usage.EntryId, SourceRef = entry.Usage.SourceRef, UserId = entry.Usage.UserId, StartUtc = entry.Usage.StartUtc, Minutes = entry.Usage.Minutes })
                        .ToList());

            return AgreementsTests.Kit.CreateAsync(services => services.AddSingleton(provider.Object));
        }
    }

    private static DateTime At(int month, int day, int year = 2026)
        => new(year, month, day, 12, 0, 0, DateTimeKind.Utc);

    private static Task<AgreementsTests.Kit> CreateKitAsync(params AgreementUsage[] entries)
    {
        var provider = new Mock<IAgreementUsageProvider>();
        provider.SetupGet(value => value.Name).Returns("WorkOrders");
        provider.Setup(value => value.ListAsync(It.IsAny<Agreement>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Agreement _, DateTime from, DateTime to, CancellationToken _) =>
                entries.Where(entry => entry.StartUtc >= from && entry.StartUtc < to)
                    .Select(entry => new AgreementUsage { Source = entry.Source, EntryId = entry.EntryId, SourceRef = entry.SourceRef, StartUtc = entry.StartUtc, Minutes = entry.Minutes })
                    .ToList());

        return AgreementsTests.Kit.CreateAsync(services => services.AddSingleton(provider.Object));
    }

    private static Task<Agreement> CreateNovemberAsync(AgreementsTests.Kit kit, int? renewalMonths = null)
        => kit.CreateAsync(item =>
        {
            item.Name = "Support";
            item.Status = AgreementStatus.Active;
            item.StartDate = new DateOnly(2026, 11, 1);
            item.EndDate = new DateOnly(2026, 11, 30);
            item.RenewalPolicy = renewalMonths is null ? null : new AgreementRenewalPolicy { TermMonths = renewalMonths };
            item.Entitlements = [new AgreementEntitlement { Id = "h", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month, OverageRate = 150m }];
        });

    private static (IAgreementObserver Observer, List<AgreementLateAdjustment> Told) Listen()
    {
        var told = new List<AgreementLateAdjustment>();
        var observer = new Mock<IAgreementObserver>();
        observer.Setup(value => value.OnLateUsageAsync(It.IsAny<Agreement>(), It.IsAny<AgreementLateAdjustment>(), It.IsAny<CancellationToken>()))
            .Callback((Agreement _, AgreementLateAdjustment adjustment, CancellationToken _) => told.Add(adjustment))
            .Returns(Task.CompletedTask);

        return (observer.Object, told);
    }
}
