using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// The periods of an agreement's entitlements close some days after they end: each is kept as it was and told once, with
/// an id that never changes, and nothing done to the agreement since changes it. What is logged for it later counts in the
/// next period.
/// </summary>
public sealed class AgreementPeriodsTests
{
    private const string AnHour = "h";

    [Fact]
    public async Task APeriod_ClosesOnce_ThreeDaysAfterItsEnd_AndLaterWorkCountsInTheNext()
    {
        // Arrange (10 hours a month since 1 September, added on 16 November; 12 used in November)
        var (observer, told) = Listen();
        await using var kit = await AgreementsTests.Kit.CreateAsync(services => services.AddSingleton(observer));
        var agreement = await CreateAsync(kit);
        kit.Usage.Add((agreement.ItemId, At(11, 10), 720));

        // Act: before the late work is due, when the period closes, and an hour later.
        kit.Now = At(12, 3);
        await kit.RunLifecycleAsync();
        var early = told.Count;
        kit.Now = At(12, 4);
        await kit.RunLifecycleAsync();
        kit.Now = At(12, 4).AddHours(1);
        await kit.RunLifecycleAsync();
        kit.Usage.Add((agreement.ItemId, At(11, 20), 120));
        kit.Usage.Add((agreement.ItemId, At(12, 5), 60));
        var november = await PeriodAsync(kit, agreement.ItemId, new DateOnly(2026, 11, 30));
        var december = await PeriodAsync(kit, agreement.ItemId, new DateOnly(2026, 12, 6));
        kit.Now = new DateTime(2027, 1, 4, 12, 0, 0, DateTimeKind.Utc);
        await kit.RunLifecycleAsync();
        var january = await PeriodAsync(kit, agreement.ItemId, new DateOnly(2027, 1, 4));
        var stored = await FindAsync(kit, agreement.ItemId);

        // Assert: September and October ended before the site had the agreement, so they are kept without a call.
        Assert.Equal(0, early);
        Assert.Equal([$"{agreement.ItemId}:h:2026-11-01", $"{agreement.ItemId}:h:2026-12-01"], told.Select(period => period.Id));
        Assert.Equal((600m, 720m, 120m, 150m), (told[0].Allowance, told[0].Used, told[0].Overage, told[0].OverageRate));
        Assert.Equal((new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)), (told[0].Start, told[0].End));
        Assert.Equal([true, true, false, false], stored.ClosedPeriods.Select(period => period.IsHistory));

        // The two hours logged late count in December, which says so, and never again.
        Assert.Equal((720m, 120m, told[0].Id), (november.Used, november.Overage, november.ClosedPeriodId));
        Assert.Equal((180m, new DateOnly(2026, 11, 1)), (december.Used, december.Entries[0].LateForPeriod));
        Assert.Equal((told[0].Id, 120m), (Assert.Single(told[1].LateUsage).PeriodId, told[1].LateUsage[0].Amount));
        Assert.Equal(120m, stored.ClosedPeriods[2].CountedLater);
        Assert.Equal(0m, january.Used);
    }

    [Fact]
    public async Task ACanceledAgreement_ClosesItsLastPeriodOnTheDayItWasCanceled_AndKeepsWhenItWasSuspended()
    {
        // Arrange
        var (observer, told) = Listen();
        await using var kit = await AgreementsTests.Kit.CreateAsync(services => services.AddSingleton(observer));
        var agreement = await CreateAsync(kit);
        kit.Usage.Add((agreement.ItemId, At(11, 17), 60));

        // Act
        kit.Now = At(11, 18);
        await ApplyAsync(kit, agreement.ItemId, AgreementAction.Suspend);
        kit.Now = At(11, 20);
        await ApplyAsync(kit, agreement.ItemId, AgreementAction.Resume);
        kit.Now = At(11, 25);
        await ApplyAsync(kit, agreement.ItemId, AgreementAction.Cancel);
        kit.Now = At(11, 29);
        await kit.RunLifecycleAsync();
        await kit.RunLifecycleAsync();
        var stored = await FindAsync(kit, agreement.ItemId);

        // Assert
        var closed = Assert.Single(told);
        Assert.Equal((new DateOnly(2026, 11, 25), 60m), (closed.End, closed.Used));
        Assert.True(stored.PeriodsSettled);
        Assert.Equal(At(11, 25), stored.CanceledUtc);
        Assert.Equal((At(11, 18), At(11, 20)), (Assert.Single(stored.Suspensions).FromUtc, stored.Suspensions[0].ToUtc));
    }

    [Fact]
    public async Task APeriod_WaitsForItsUsage_WhenAProviderFails()
    {
        // Arrange
        var (observer, told) = Listen();
        var broken = true;
        var provider = new Mock<IAgreementUsageProvider>();
        provider.SetupGet(value => value.Name).Returns("Broken");
        provider.Setup(value => value.ListAsync(It.IsAny<Agreement>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .Returns(() => broken ? throw new InvalidOperationException("Broken") : Task.FromResult<IReadOnlyList<AgreementUsage>>([]));
        await using var kit = await AgreementsTests.Kit.CreateAsync(services => services.AddSingleton(observer).AddSingleton(provider.Object));
        var agreement = await CreateAsync(kit);
        kit.Now = At(12, 4);

        // Act
        await kit.RunLifecycleAsync();
        var whileBroken = (await FindAsync(kit, agreement.ItemId)).ClosedPeriods.Count;
        broken = false;
        await kit.RunLifecycleAsync();

        // Assert
        Assert.Equal(0, whileBroken);
        Assert.Single(told);
    }

    [Fact]
    public async Task NoPeriodCloses_BeforeTheUpgradeIsVerified()
    {
        // Arrange
        var state = new AgreementEntitlementsStepTests.InMemoryShapeState();
        await using var kit = await AgreementsTests.Kit.CreateAsync(services => services.AddSingleton<IAgreementShapeState>(state));
        var agreement = await CreateAsync(kit);
        kit.Now = At(12, 4);

        // Act
        await kit.RunLifecycleAsync();
        var before = (await FindAsync(kit, agreement.ItemId)).ClosedPeriods.Count;
        await state.SaveEntitlementsReportAsync(new AgreementEntitlementsReport { CompletedUtc = At(11, 20) });
        await kit.RunLifecycleAsync();
        var after = (await FindAsync(kit, agreement.ItemId)).ClosedPeriods.Count;

        // Assert
        Assert.Equal((0, 3), (before, after));
    }

    [Fact]
    public async Task ReplacingAnEntitlement_MovesNoneOfItsEarlierUsage()
    {
        // Arrange: 5 hours used in October and 4 in November.
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var agreement = await CreateAsync(kit);
        kit.Usage.Add((agreement.ItemId, At(10, 10), 300));
        kit.Usage.Add((agreement.ItemId, At(11, 10), 240));

        // Act: the monthly hours are replaced by 40 hours a quarter.
        await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var stored = await manager.FindByIdAsync(agreement.ItemId, TestContext.Current.CancellationToken);
            stored.Entitlements = [new AgreementEntitlement { Kind = EntitlementKind.Hours, Amount = 2400, Period = EntitlementPeriod.Month }];
            await manager.UpdateAsync(stored, cancellationToken: TestContext.Current.CancellationToken);
        });
        var stored = await FindAsync(kit, agreement.ItemId);
        var october = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementBalanceService>().GetEntitlementBalancesAsync(stored, new DateOnly(2026, 10, 15), TestContext.Current.CancellationToken), commit: false);
        var november = await PeriodAsync(kit, agreement.ItemId, new DateOnly(2026, 11, 16));

        // Assert: it counts from this month; October stays with the entitlement it was drawn from.
        Assert.Equal(new DateOnly(2026, 11, 1), stored.Entitlements[0].From);
        Assert.Empty(october[0].Periods);
        Assert.Equal((2400m, 240m), (november.Allowance, november.Used));
        Assert.Equal(300m, stored.ClosedPeriods.Single(period => period.Start == new DateOnly(2026, 10, 1)).Used);
    }

    [Fact]
    public async Task AnExtendedBlock_GoesOnWithWhatIsLeft()
    {
        // Arrange: a block of 10 hours to 30 November, 7 used; it closed on 4 December.
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var agreement = await kit.CreateAsync(item =>
        {
            item.Name = "Block";
            item.Status = AgreementStatus.Active;
            item.StartDate = new DateOnly(2026, 11, 1);
            item.EndDate = new DateOnly(2026, 11, 30);
            item.Entitlements = [new AgreementEntitlement { Id = AnHour, Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Term }];
        });
        kit.Usage.Add((agreement.ItemId, At(11, 10), 420));
        kit.Now = At(12, 4);
        await kit.RunLifecycleAsync();

        // Act
        var amended = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementAmendmentService>().AmendAsync(agreement.ItemId, item => item.EndDate = new DateOnly(2027, 1, 31), "A longer project", cancellationToken: TestContext.Current.CancellationToken));
        var period = await PeriodAsync(kit, agreement.ItemId, new DateOnly(2026, 12, 10));

        // Assert
        Assert.True(amended.Succeeded, string.Join(" ", amended.Errors));
        Assert.Equal((new DateOnly(2026, 12, 1), 180m), (period.Start, period.Allowance));
    }

    [Fact]
    public async Task AnExpiredAgreement_ThatRunsLonger_IsInForceAgain_AndGivesTheMonthOnce()
    {
        // Arrange: 10 hours a month to 20 November, 7 of them used; it expired and its last period closed.
        var moves = new List<(AgreementStatus, AgreementStatus)>();
        var observer = new Mock<IAgreementObserver>();
        observer.Setup(value => value.OnStatusChangedAsync(It.IsAny<Agreement>(), It.IsAny<AgreementStatus>(), It.IsAny<AgreementStatus>(), It.IsAny<CancellationToken>()))
            .Callback((Agreement _, AgreementStatus from, AgreementStatus to, CancellationToken _) => moves.Add((from, to)))
            .Returns(Task.CompletedTask);
        await using var kit = await AgreementsTests.Kit.CreateAsync(services => services.AddSingleton(observer.Object));
        var agreement = await kit.CreateAsync(item =>
        {
            item.Name = "Support";
            item.Status = AgreementStatus.Active;
            item.StartDate = new DateOnly(2026, 11, 1);
            item.EndDate = new DateOnly(2026, 11, 20);
            item.Entitlements = [new AgreementEntitlement { Id = AnHour, Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month }];
        });
        kit.Usage.Add((agreement.ItemId, At(11, 10), 420));
        kit.Now = At(11, 25);
        await kit.RunLifecycleAsync();
        var expired = await FindAsync(kit, agreement.ItemId);

        // Act
        var amended = await AmendAsync(kit, agreement.ItemId, item => item.EndDate = new DateOnly(2027, 1, 31));
        var extended = await FindAsync(kit, agreement.ItemId);
        var november = await PeriodAsync(kit, agreement.ItemId, new DateOnly(2026, 11, 25));
        var december = await PeriodAsync(kit, agreement.ItemId, new DateOnly(2026, 12, 5));

        // Assert
        Assert.Equal((AgreementStatus.Expired, true), (expired.Status, expired.PeriodsSettled));
        Assert.True(amended.Succeeded, string.Join(" ", amended.Errors));
        Assert.Equal((AgreementStatus.Active, false), (extended.Status, extended.PeriodsSettled));
        Assert.Equal([(AgreementStatus.Active, AgreementStatus.Expired), (AgreementStatus.Expired, AgreementStatus.Active)], moves);
        Assert.Equal((new DateOnly(2026, 11, 21), 180m), (november.Start, november.Allowance));
        Assert.Equal(600m, december.Allowance);
    }

    [Theory]
    [InlineData("Asia/Tokyo", "2026-10-31T23:30:00Z")]
    [InlineData("America/New_York", "2026-11-01T02:00:00Z")]
    public async Task AnotherTimeZone_CountsNoUsageTwice_NorLosesAny(string timeZoneId, string usedUtc)
    {
        // Arrange: an hour close to midnight on 31 October, by the time zone the agreement had (UTC).
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var agreement = await CreateAsync(kit);
        var used = DateTime.Parse(usedUtc, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal);
        kit.Usage.Add((agreement.ItemId, used, 60));

        // Act: October closes with the change.
        var amended = await AmendAsync(kit, agreement.ItemId, item => item.TimeZoneId = timeZoneId);
        var stored = await FindAsync(kit, agreement.ItemId);
        var october = await PeriodAsync(kit, agreement.ItemId, new DateOnly(2026, 10, 15));
        var november = await PeriodAsync(kit, agreement.ItemId, new DateOnly(2026, 11, 16));

        // Assert: the hour is in the one period it was in, and no late work of October.
        Assert.True(amended.Succeeded, string.Join(" ", amended.Errors));
        Assert.Equal(new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc), stored.ClosedPeriods.Single(period => period.Start == new DateOnly(2026, 10, 1)).EndUtc);
        Assert.Equal(used.Month == 10 ? (60m, 0m) : (0m, 60m), (october.Used, november.Used));
        Assert.Equal(used.Month == 10 ? 1 : 0, october.Entries.Count);
        Assert.DoesNotContain(november.Entries, entry => entry.LateForPeriod is not null);
    }

    [Fact]
    public async Task ARemovedEntitlement_ClosesItsOpenPeriodAtTheChange()
    {
        // Arrange: 12 of 10 hours used this month.
        var (observer, told) = Listen();
        await using var kit = await AgreementsTests.Kit.CreateAsync(services => services.AddSingleton(observer));
        var agreement = await CreateAsync(kit);
        kit.Usage.Add((agreement.ItemId, At(11, 10), 720));

        // Act
        var amended = await AmendAsync(kit, agreement.ItemId, item => item.Entitlements = []);

        // Assert: its overage is kept, and told to whoever bills it.
        Assert.True(amended.Succeeded, string.Join(" ", amended.Errors));
        var closed = Assert.Single(told);
        Assert.Equal((new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 16)), (closed.Start, closed.End));
        Assert.Equal((720m, 120m), (closed.Used, closed.Overage));
    }

    [Fact]
    public async Task ABlockReplacedByAMonthlyAllowance_ClosesBeforeTheAllowanceStarts()
    {
        // Arrange: a block since 1 September with an hour used in October and two in November.
        var (observer, told) = Listen();
        await using var kit = await AgreementsTests.Kit.CreateAsync(services => services.AddSingleton(observer));
        var agreement = await kit.CreateAsync(item =>
        {
            item.Name = "Block";
            item.Status = AgreementStatus.Active;
            item.StartDate = new DateOnly(2026, 9, 1);
            item.Entitlements = [new AgreementEntitlement { Id = "block", Kind = EntitlementKind.Hours, Amount = 6000, Period = EntitlementPeriod.Term }];
        });
        kit.Usage.Add((agreement.ItemId, At(10, 10), 60));
        kit.Usage.Add((agreement.ItemId, At(11, 10), 120));

        // Act
        await AmendAsync(kit, agreement.ItemId, item => item.Entitlements = [new AgreementEntitlement { Id = "month", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month }]);
        var stored = await FindAsync(kit, agreement.ItemId);
        var november = await PeriodAsync(kit, agreement.ItemId, new DateOnly(2026, 11, 16));

        // Assert: each hour counts once.
        var block = Assert.Single(stored.ClosedPeriods);
        Assert.Equal((new DateOnly(2026, 9, 1), new DateOnly(2026, 10, 31), 60m, EntitlementPeriod.Term), (block.Start, block.End, block.Used, block.Period));
        Assert.Equal((new DateOnly(2026, 11, 1), 120m), (november.Start, november.Used));
    }

    [Fact]
    public async Task ARenewalMadeLate_ClosesItsPeriodsAsTheSitesOwn()
    {
        // Arrange: the agreement ends on 30 November, and the site is next up on 10 January.
        var (observer, told) = Listen();
        await using var kit = await AgreementsTests.Kit.CreateAsync(services => services.AddSingleton(observer));
        var agreement = await kit.CreateAsync(item =>
        {
            item.Name = "Support";
            item.Status = AgreementStatus.Active;
            item.StartDate = new DateOnly(2026, 11, 1);
            item.EndDate = new DateOnly(2026, 11, 30);
            item.RenewalPolicy = new AgreementRenewalPolicy { AutoRenew = true, TermMonths = 12 };
            item.Entitlements = [new AgreementEntitlement { Id = AnHour, Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month }];
        });
        kit.Now = new DateTime(2027, 1, 10, 12, 0, 0, DateTimeKind.Utc);

        // Act: the first run renews it, the second works on the renewal.
        await kit.RunLifecycleAsync();
        var renewalId = (await FindAsync(kit, agreement.ItemId)).RenewedById;
        kit.Usage.Add((renewalId, At(12, 10), 720));
        await kit.RunLifecycleAsync();

        // Assert
        var december = Assert.Single(told, period => period.Id.StartsWith(renewalId, StringComparison.Ordinal));
        Assert.Equal((new DateOnly(2026, 12, 1), 120m, false), (december.Start, december.Overage, december.IsHistory));
    }

    [Fact]
    public async Task ChangingTerms_WhenTheUsageCantBeRead_IsRefusedWithTheReason()
    {
        // Arrange
        var broken = true;
        var provider = new Mock<IAgreementUsageProvider>();
        provider.SetupGet(value => value.Name).Returns("Broken");
        provider.Setup(value => value.ListAsync(It.IsAny<Agreement>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .Returns(() => broken ? throw new InvalidOperationException("Broken") : Task.FromResult<IReadOnlyList<AgreementUsage>>([]));
        await using var kit = await AgreementsTests.Kit.CreateAsync(services => services.AddSingleton(provider.Object));
        var agreement = await CreateAsync(kit);

        // Act
        var refused = await AmendAsync(kit, agreement.ItemId, item => item.Entitlements[0].Amount = 1200);
        var unchanged = await FindAsync(kit, agreement.ItemId);
        broken = false;
        var amended = await AmendAsync(kit, agreement.ItemId, item => item.Entitlements[0].Amount = 1200);

        // Assert
        Assert.Contains("can't be read now", Assert.Single(refused.Errors), StringComparison.Ordinal);
        Assert.Equal((600m, 0), (unchanged.Entitlements[0].Amount, unchanged.ClosedPeriods.Count));
        Assert.True(amended.Succeeded, string.Join(" ", amended.Errors));
    }

    [Fact]
    public async Task ASaveThatChangesNoTerm_LeavesNoAmendment()
    {
        // Arrange
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var agreement = await CreateAsync(kit);

        // Act
        await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var stored = await manager.FindByIdAsync(agreement.ItemId, TestContext.Current.CancellationToken);
            stored.Name = "Another name";
            stored.Notes = "Call first";
            await manager.UpdateAsync(stored, cancellationToken: TestContext.Current.CancellationToken);
        });
        kit.Now = At(12, 4);
        await kit.RunLifecycleAsync();
        var amendments = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementAmendmentService>().ListAsync(agreement.ItemId, TestContext.Current.CancellationToken), commit: false);

        // Assert
        Assert.Empty(amendments);
    }

    [Theory]
    [InlineData("kind")]
    [InlineData("money")]
    [InlineData("top-up")]
    [InlineData("milestone")]
    public async Task TermsNothingBills_AreRefused_UntilAFeatureBillsThem(string term)
    {
        // Arrange
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        await using var billing = await AgreementsTests.Kit.CreateAsync(services => services.AddAgreementBilling(options =>
        {
            options.PricedTopUps = true;
            options.MoneyEntitlements = true;
            options.Milestones = true;
        }));

        // Act
        var without = await ValidateAsync(kit, term);
        var with = await ValidateAsync(billing, term);

        // Assert
        Assert.Contains("none is on", Assert.Single(without), StringComparison.Ordinal);
        Assert.Empty(with);
    }

    private static Task<List<string>> ValidateAsync(AgreementsTests.Kit kit, string term)
        => kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var agreement = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            agreement.Name = "Terms";
            agreement.Currency = "USD";
            agreement.Kind = term == "kind" ? AgreementKinds.Retainer : AgreementKinds.RecurringService;
            agreement.Entitlements = term switch
            {
                "money" => [new AgreementEntitlement { Kind = EntitlementKind.Money, Amount = 500 }],
                "top-up" => [new AgreementEntitlement { Kind = EntitlementKind.Hours, Amount = 600, TopUp = new EntitlementTopUp { ThresholdPercent = 90, Amount = 60, Price = 100 } }],
                _ => [],
            };
            agreement.Milestones = term == "milestone" ? [new AgreementMilestone { Name = "Go live", Amount = 100 }] : [];

            return (await manager.ValidateAsync(agreement, TestContext.Current.CancellationToken)).Errors.Select(error => error.ErrorMessage).ToList();
        }, commit: false);

    private static (IAgreementObserver Observer, List<AgreementClosedPeriod> Told) Listen()
    {
        var told = new List<AgreementClosedPeriod>();
        var observer = new Mock<IAgreementObserver>();
        observer.Setup(value => value.OnPeriodClosedAsync(It.IsAny<Agreement>(), It.IsAny<AgreementClosedPeriod>(), It.IsAny<CancellationToken>()))
            .Callback((Agreement _, AgreementClosedPeriod period, CancellationToken _) => told.Add(period))
            .Returns(Task.CompletedTask);

        return (observer.Object, told);
    }

    internal static DateTime At(int month, int day)
        => new(2026, month, day, 12, 0, 0, DateTimeKind.Utc);

    internal static Task<Agreement> CreateAsync(AgreementsTests.Kit kit)
        => kit.CreateAsync(item =>
        {
            item.Name = "Support";
            item.Status = AgreementStatus.Active;
            item.StartDate = new DateOnly(2026, 9, 1);
            item.Entitlements = [new AgreementEntitlement { Id = AnHour, Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month, OverageRate = 150m }];
        });

    internal static async Task ApplyAsync(AgreementsTests.Kit kit, string id, AgreementAction action)
    {
        var result = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(id, action, TestContext.Current.CancellationToken));
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
    }

    internal static Task<AgreementCommandResult> AmendAsync(AgreementsTests.Kit kit, string id, Action<Agreement> change)
        => kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementAmendmentService>().AmendAsync(id, change, "Agreed with the client", cancellationToken: TestContext.Current.CancellationToken));

    internal static Task<Agreement> FindAsync(AgreementsTests.Kit kit, string id)
        => kit.Harness.RunAsync(async services => await services.GetRequiredService<IAgreementManager>().FindByIdAsync(id, TestContext.Current.CancellationToken), commit: false);

    internal static Task<EntitlementPeriodBalance> PeriodAsync(AgreementsTests.Kit kit, string id, DateOnly day)
        => kit.Harness.RunAsync(async services =>
        {
            var agreement = await services.GetRequiredService<IAgreementManager>().FindByIdAsync(id, TestContext.Current.CancellationToken);

            return (await services.GetRequiredService<IAgreementBalanceService>().GetEntitlementBalancesAsync(agreement, day, TestContext.Current.CancellationToken))[0].Current;
        }, commit: false);
}
