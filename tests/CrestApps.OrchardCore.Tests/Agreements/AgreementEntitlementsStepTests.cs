using System.Globalization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// The step that writes entitlements from agreements' earlier hours (WP06-T03, recipe R7), against the golden migration
/// fixture: it writes what <c>expected-records.json</c> lists, its report matches <c>expected-report.json</c>, a second
/// run writes nothing; it compares only the agreements it migrated, from their start, so it verifies on normal data, and
/// tells the administrators once; an agreement whose entitlements were changed reads them at once.
/// </summary>
public sealed class AgreementEntitlementsStepTests
{
    [Fact]
    public async Task TheStep_WritesTheFixturesEntitlements_ReportsAsExpected_AndASecondRunWritesNothing()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var expected = AgreementFixtures.MigrationReport;
        var records = AgreementFixtures.MigrationRecords["agreements"].AsArray();

        // Act
        var first = await RunAsync(harness);
        var second = await RunAsync(harness);
        var stored = await harness.RunAsync(async services => await services.GetRequiredService<ICatalog<Agreement>>().GetAllAsync(TestContext.Current.CancellationToken), commit: false);

        // Assert
        var report = expected["entitlements"];
        Assert.Equal(report["agreementsRead"].GetValue<int>(), first.AgreementsRead);
        Assert.Equal(report["writtenIds"].AsArray().Select(id => id.GetValue<string>()), first.WrittenIds);
        Assert.Equal(report["skippedNoHoursIds"].AsArray().Select(id => id.GetValue<string>()), first.SkippedNoHoursIds);
        Assert.Equal(report["skippedAlreadyMigratedIds"].AsArray().Select(id => id.GetValue<string>()), first.SkippedAlreadyMigratedIds);
        Assert.Equal(report["balanceChecks"].GetValue<int>(), first.Balances.Count);
        Assert.Equal(report["mismatches"].GetValue<int>(), first.Mismatches);
        Assert.Equal(
            report["balances"].AsArray().Select(check => Line(check["agreement"].GetValue<string>(), check["date"].GetValue<string>(), check["after"])),
            first.Balances.Select(check => Line(check.AgreementId, check.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), check.After)));
        Assert.True(first.Verified);

        var rerun = expected["entitlementsRerun"];
        Assert.Equal(rerun["written"].GetValue<int>(), second.WrittenIds.Count);
        Assert.Equal(rerun["skippedNoHours"].GetValue<int>(), second.SkippedNoHoursIds.Count);
        Assert.Equal(rerun["skippedAlreadyMigrated"].GetValue<int>(), second.SkippedAlreadyMigratedIds.Count);
        Assert.Equal(rerun["mismatches"].GetValue<int>(), second.Mismatches);

        foreach (var record in records)
        {
            var agreement = stored.Single(item => item.ItemId == record["agreement"].GetValue<string>());
            var entitlements = record["entitlements"].AsArray();

            Assert.Equal(entitlements.Count, agreement.Entitlements.Count);

            for (var index = 0; index < entitlements.Count; index++)
            {
                var entitlement = entitlements[index];
                var actual = agreement.Entitlements[index];

                Assert.Equal(entitlement["Kind"].GetValue<string>(), actual.Kind.ToString());
                Assert.Equal(AgreementFixtures.Decimal(entitlement["Amount"]), actual.Amount);
                Assert.Equal(entitlement["Period"].GetValue<string>(), actual.Period.ToString());
                Assert.Equal(entitlement["Rollover"]["Mode"].GetValue<string>(), actual.Rollover.Mode.ToString());
                Assert.Empty(actual.Purchases);
            }

            Assert.Equal(record["roundingMinutes"].GetValue<int>(), agreement.Hours.RoundingMinutes);
            Assert.Equal(record["hoursKept"]["Kind"].GetValue<string>(), agreement.Hours.Kind.ToString());
            Assert.Equal(AgreementFixtures.Decimal(record["hoursKept"]["Hours"]), agreement.Hours.Hours);
        }
    }

    [Fact]
    public async Task AMigratedAgreementWhoseEntitlementsWereChanged_ReadsTheChangedEntitlements_BeforeTheStepIsVerified()
    {
        // Arrange (10 hours of earlier hours; the editor, which shows only the entitlements, changed the step's copy to
        // 20 hours; the step has not verified yet)
        var state = new InMemoryShapeState();
        var agreement = new Agreement
        {
            ItemId = "gold",
            Status = AgreementStatus.Active,
            StartDate = new DateOnly(2026, 1, 1),
            Hours = new AgreementHours { Kind = AgreementHoursKind.Block, Hours = 10 },
            Entitlements = [new AgreementEntitlement { Id = "e", Kind = EntitlementKind.Hours, Amount = 1200, Period = EntitlementPeriod.Term }],
        };
        var service = new AgreementBalanceService(null, new AgreementStore(null), [], Mock.Of<IClock>(value => value.UtcNow == AgreementsTests.Noon), Microsoft.Extensions.Logging.Abstractions.NullLogger<AgreementBalanceService>.Instance, state);

        // Act
        var balance = await service.GetBalanceAsync(agreement, cancellationToken: TestContext.Current.CancellationToken);

        // Assert: the 20 hours the editor saved, not the earlier 10.
        Assert.False(await state.EntitlementsVerifiedAsync());
        Assert.Equal(1200, balance.CoveredMinutes);
    }

    [Fact]
    public async Task TheStep_VerifiesOnNormalData_EntitlementsOnly_FutureStart_AndAnAllowanceStartedAfterTheFifteenth()
    {
        // Arrange (now is 2026-12-03): an agreement made from a type with an hours entitlement and no earlier hours; a
        // block of hours that starts next month; and a monthly allowance that started on 2026-11-20, after the 15th of
        // last month, the day the step also checks for an allowance.
        var (notifier, sent) = AgreementShapeReportNotifierTests.Create();
        await using var harness = await CreateHarnessAsync(
            [
                new Agreement
                {
                    ItemId = "from-type",
                    Name = "From a type",
                    Status = AgreementStatus.Active,
                    StartDate = new DateOnly(2026, 10, 1),
                    Kind = AgreementKinds.RecurringService,
                    Hours = new AgreementHours { Kind = AgreementHoursKind.None },
                    Entitlements = [new AgreementEntitlement { Id = "e", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month }],
                },
                new Agreement
                {
                    ItemId = "future",
                    Name = "Starts next month",
                    Status = AgreementStatus.Active,
                    StartDate = new DateOnly(2027, 1, 1),
                    Hours = new AgreementHours { Kind = AgreementHoursKind.Block, Hours = 20 },
                },
                new Agreement
                {
                    ItemId = "late-allowance",
                    Name = "Started after the 15th",
                    Status = AgreementStatus.Active,
                    StartDate = new DateOnly(2026, 11, 20),
                    Hours = new AgreementHours { Kind = AgreementHoursKind.MonthlyAllowance, Hours = 10 },
                },
            ],
            notifier);

        // Act
        var first = await RunAsync(harness, []);
        var second = await RunAsync(harness, []);
        var verified = await harness.RunAsync(services => services.GetRequiredService<IAgreementShapeState>().EntitlementsVerifiedAsync(), commit: false);

        // Assert: only the two agreements the step migrated are compared, each from its start; all match.
        Assert.Equal(["future", "late-allowance"], first.WrittenIds);
        Assert.Equal(["from-type"], first.SkippedAlreadyMigratedIds);
        Assert.DoesNotContain(first.Balances, check => check.AgreementId == "from-type");
        Assert.DoesNotContain(first.Balances, check => check.AgreementId == "future");
        Assert.Equal([new DateOnly(2026, 12, 3)], first.Balances.Where(check => check.AgreementId == "late-allowance").Select(check => check.Date));
        Assert.True(first.Verified);
        Assert.True(second.Verified);
        Assert.True(verified);

        // The administrators heard once, that two agreements were upgraded; the rerun told nobody.
        var message = Assert.Single(sent);
        Assert.Equal("2 agreements were upgraded", message.Subject);
    }

    [Fact]
    public async Task AnUnverifiedStep_TellsTheAdministratorsOnce_ThoughItRunsAgainEveryMinute()
    {
        // Arrange: a usage provider whose answer changes between the two reads of each check, so the balances differ.
        var (notifier, sent) = AgreementShapeReportNotifierTests.Create();
        await using var harness = await CreateHarnessAsync(
            [
                new Agreement
                {
                    ItemId = "block",
                    Name = "Block",
                    Status = AgreementStatus.Active,
                    StartDate = new DateOnly(2026, 1, 1),
                    Hours = new AgreementHours { Kind = AgreementHoursKind.Block, Hours = 10 },
                },
            ],
            notifier);
        var flipping = new FlippingUsageProvider();

        // Act
        var runs = new List<AgreementEntitlementsReport>();

        for (var run = 0; run < 3; run++)
        {
            runs.Add(await RunAsync(harness, [flipping]));
        }

        // Assert: every run found the difference and stays unverified; the administrators heard about it once.
        Assert.All(runs, report => Assert.False(report.Verified));
        Assert.Single(sent);
    }

    [Fact]
    public async Task ARun_GoesOnFromItsCursor_AsOfTheTimeThePassStarted_AndKeepsOnlyWhatDiffers()
    {
        // Arrange: three agreements, the first done by an earlier run of the pass, and a timer that runs all the while, so
        // each reading of the clock counts a second more.
        var now = AgreementFixtures.MigrationNow;
        var clock = new Mock<IClock>();
        clock.SetupGet(value => value.UtcNow).Returns(() => now = now.AddSeconds(1));
        var timer = new RunningTimerProvider(clock.Object);
        await using var harness = await CreateHarnessAsync([Block("a"), Block("b"), Block("c")], observer: null, services => services
            .AddSingleton(clock.Object)
            .AddSingleton<IAgreementUsageProvider>(timer));
        var context = new ResumableStepContext { Cursor = "a" };
        context.Data["PassUtc"] = "2026-12-01T08:00:00.0000000Z";
        context.Data["Report"] = """{ "AgreementsRead": 1, "Written": 1, "BalancesCompared": 1 }""";

        // Act
        var done = await harness.RunAsync(services => services.GetRequiredService<AgreementEntitlementsStep>().RunAsync(context, TestContext.Current.CancellationToken));
        var (report, first) = await harness.RunAsync(async services => (
            await services.GetRequiredService<IAgreementShapeState>().GetEntitlementsReportAsync(),
            await services.GetRequiredService<ICatalog<Agreement>>().FindByIdAsync("a", TestContext.Current.CancellationToken)), commit: false);
        var stored = System.Text.Json.JsonSerializer.Serialize(report);

        // Assert: verified though the clock moved, with every agreement counted; the first wasn't read again.
        Assert.True(done);
        Assert.Equal((3, 3, 3, 0), (report.AgreementsRead, report.Written, report.BalancesCompared, report.Mismatches));
        Assert.Empty(first.Entitlements);
        Assert.Equal([new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc)], timer.Read.Distinct());
        Assert.Null(context.Cursor);
        Assert.Empty(context.Data);
        Assert.DoesNotContain("\"b\"", stored, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADifference_IsKept_AndThePassIsMadeAgainAnHourLater_NotEachMinute()
    {
        // Arrange
        var now = AgreementFixtures.MigrationNow;
        var clock = new Mock<IClock>();
        clock.SetupGet(value => value.UtcNow).Returns(() => now);
        var flipping = new FlippingUsageProvider();
        await using var harness = await CreateHarnessAsync([Block("block")], observer: null, services => services
            .AddSingleton(clock.Object)
            .AddSingleton<IAgreementUsageProvider>(flipping));
        var context = new ResumableStepContext();

        async Task<bool> RunStepAsync()
            => await harness.RunAsync(services => services.GetRequiredService<AgreementEntitlementsStep>().RunAsync(context, TestContext.Current.CancellationToken));

        // Act
        var first = await RunStepAsync();
        var report = await harness.RunAsync(services => services.GetRequiredService<IAgreementShapeState>().GetEntitlementsReportAsync(), commit: false);
        var reads = flipping.Reads;
        now = now.AddMinutes(1);
        var aMinuteLater = await RunStepAsync();
        var readsAMinuteLater = flipping.Reads;
        now = now.AddHours(1);
        await RunStepAsync();

        // Assert
        Assert.False(first);
        Assert.False(aMinuteLater);
        Assert.Equal((1, "block"), (report.Mismatches, Assert.Single(report.Differences).AgreementId));
        Assert.Equal(reads, readsAMinuteLater);
        Assert.True(flipping.Reads > reads);
    }

    [Fact]
    public async Task TheUpgrade_LeavesNoAmendment()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();

        // Act
        await RunAsync(harness);
        var amendments = await harness.RunAsync(async services => await services.GetRequiredService<AgreementAmendmentStore>().GetAllAsync(TestContext.Current.CancellationToken), commit: false);

        // Assert
        Assert.Empty(amendments);
    }

    private static Agreement Block(string id)
        => new()
        {
            ItemId = id,
            Name = id,
            Status = AgreementStatus.Active,
            StartDate = new DateOnly(2026, 1, 1),
            Hours = new AgreementHours { Kind = AgreementHoursKind.Block, Hours = 10 },
        };

    private static string Line(string agreementId, string date, System.Text.Json.Nodes.JsonNode after)
        => after is null
            ? $"{agreementId} {date} none"
            : $"{agreementId} {date} {after["periodStart"]} {after["periodEnd"]} {after["coveredMinutes"].GetValue<double>()} {after["usedMinutes"].GetValue<double>()} {after["leftMinutes"].GetValue<double>()} {after["overageMinutes"].GetValue<double>()}";

    private static string Line(string agreementId, string date, AgreementBalanceSnapshot after)
        => after is null
            ? $"{agreementId} {date} none"
            : $"{agreementId} {date} {after.PeriodStart:yyyy-MM-dd} {after.PeriodEnd:yyyy-MM-dd} {after.CoveredMinutes} {after.UsedMinutes} {after.LeftMinutes} {after.OverageMinutes}";

    private static Task<AgreementEntitlementsReport> RunAsync(CalendarTestHarness harness)
        => RunAsync(harness, [AgreementFixtures.MigrationUsageProvider()]);

    private static Task<AgreementEntitlementsReport> RunAsync(CalendarTestHarness harness, IEnumerable<IAgreementUsageProvider> providers)
        => harness.RunAsync(services => services.GetRequiredService<AgreementEntitlementsStep>().RunAsync(AgreementFixtures.MigrationNow, providers: providers, cancellationToken: TestContext.Current.CancellationToken));

    private static Task<CalendarTestHarness> CreateHarnessAsync()
        => CreateHarnessAsync(AgreementFixtures.MigrationAgreements(), observer: null);

    private static async Task<CalendarTestHarness> CreateHarnessAsync(IEnumerable<Agreement> agreements, IAgreementShapeReportObserver observer, Action<IServiceCollection> configure = null)
    {
        var harness = await CalendarTestHarness.CreateAsync(
            services =>
            {
                services.AddAgreementsCore();
                services.AddScoped<ICatalogEntryHandler<AgreementType>, AgreementTypeHandler>();
                services.AddScoped<ICatalogEntryHandler<AgreementAmendment>, AgreementAmendmentHandler>();
                services.AddSingleton(Mock.Of<IClock>(value => value.UtcNow == AgreementFixtures.MigrationNow));
                services.AddSingleton<IAgreementShapeState, InMemoryShapeState>();
                services.AddScoped<AgreementEntitlementsStep>();

                if (observer is not null)
                {
                    services.AddSingleton(observer);
                }

                configure?.Invoke(services);
            },
            AgreementsIndexSchema.CreateAsync,
            [new AgreementIndexProvider(), new AgreementAmendmentIndexProvider()],
            [AgreementsConstants.CollectionName]);

        await harness.RunAsync(async services =>
        {
            var store = services.GetRequiredService<ICatalog<Agreement>>();

            foreach (var agreement in agreements)
            {
                await store.CreateAsync(agreement, TestContext.Current.CancellationToken);
            }
        });

        return harness;
    }

    // Reports an hour of time on the first read of each pair and none on the second, so the hours and the entitlements
    // read different usage.
    private sealed class FlippingUsageProvider : IAgreementUsageProvider
    {
        private int _reads;

        public string Name => "Flipping";

        public int Reads => _reads;

        public Task<IReadOnlyList<AgreementUsage>> ListAsync(Agreement agreement, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<AgreementUsage>>(_reads++ % 2 == 0
                ? [new AgreementUsage { Source = Name, SourceRef = "entry", StartUtc = new DateTime(2026, 2, 2, 10, 0, 0, DateTimeKind.Utc), Minutes = 60 }]
                : []);
    }

    // A timer that started on 2 February and still runs: its minutes are those up to the time it is read as of.
    private sealed class RunningTimerProvider(IClock clock) : ITimedAgreementUsageProvider
    {
        private static readonly DateTime _start = new(2026, 2, 2, 10, 0, 0, DateTimeKind.Utc);

        public string Name => "Timer";

        public List<DateTime> Read { get; } = [];

        public Task<IReadOnlyList<AgreementUsage>> ListAsync(Agreement agreement, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default)
            => ListAsync(agreement, fromUtc, toUtc, clock.UtcNow, cancellationToken);

        public Task<IReadOnlyList<AgreementUsage>> ListAsync(Agreement agreement, DateTime fromUtc, DateTime toUtc, DateTime nowUtc, CancellationToken cancellationToken = default)
        {
            Read.Add(nowUtc);

            return Task.FromResult<IReadOnlyList<AgreementUsage>>([new AgreementUsage { Source = Name, SourceRef = "entry", StartUtc = _start, Minutes = (nowUtc - _start).TotalMinutes }]);
        }
    }

    internal sealed class InMemoryShapeState : IAgreementShapeState
    {
        private AgreementEntitlementsReport _entitlements;
        private AgreementCoverageReport _coverage;
        private bool _entitlementsVerified;
        private bool _coverageVerified;

        public Task<bool> EntitlementsVerifiedAsync() => Task.FromResult(_entitlementsVerified);

        public Task<bool> CoverageVerifiedAsync() => Task.FromResult(_coverageVerified);

        public Task<AgreementEntitlementsReport> GetEntitlementsReportAsync() => Task.FromResult(_entitlements);

        public Task<AgreementCoverageReport> GetCoverageReportAsync() => Task.FromResult(_coverage);

        public Task SaveEntitlementsReportAsync(AgreementEntitlementsReport report)
        {
            _entitlements = report;
            _entitlementsVerified |= report.Verified;

            return Task.CompletedTask;
        }

        public Task SaveCoverageReportAsync(AgreementCoverageReport report)
        {
            _coverage = report;
            _coverageVerified |= report.Verified;

            return Task.CompletedTask;
        }
    }
}
