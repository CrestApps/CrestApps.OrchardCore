using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.Extensions.DependencyInjection;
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
