using System.Globalization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// The step that writes entitlements from agreements' earlier hours (WP06-T03, recipe R7), against the golden migration
/// fixture: it writes what <c>expected-records.json</c> lists, its report matches <c>expected-report.json</c>, a second
/// run writes nothing, and an agreement that has both shapes reads its hours until the step is verified.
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
    public async Task AnAgreementWithBothShapes_ReadsItsHours_UntilTheStepIsVerified()
    {
        // Arrange (10 hours of earlier hours, and an entitlement of 20 hours written beside them)
        var state = new InMemoryShapeState();
        var agreement = new Agreement
        {
            ItemId = "gold",
            Status = AgreementStatus.Active,
            StartDate = new DateOnly(2026, 1, 1),
            Hours = new AgreementHours { Kind = AgreementHoursKind.Block, Hours = 10 },
            Entitlements = [new AgreementEntitlement { Id = "e", Kind = EntitlementKind.Hours, Amount = 1200, Period = EntitlementPeriod.Term }],
        };
        var service = new AgreementBalanceService(null, null, [], Mock.Of<IClock>(value => value.UtcNow == AgreementsTests.Noon), Microsoft.Extensions.Logging.Abstractions.NullLogger<AgreementBalanceService>.Instance, state);

        // Act
        var before = await service.GetBalanceAsync(agreement, cancellationToken: TestContext.Current.CancellationToken);
        await state.SaveEntitlementsReportAsync(new AgreementEntitlementsReport());
        var after = await service.GetBalanceAsync(agreement, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(600, before.CoveredMinutes);
        Assert.Equal(1200, after.CoveredMinutes);
    }

    private static string Line(string agreementId, string date, System.Text.Json.Nodes.JsonNode after)
        => after is null
            ? $"{agreementId} {date} none"
            : $"{agreementId} {date} {after["periodStart"]} {after["periodEnd"]} {after["coveredMinutes"].GetValue<double>()} {after["usedMinutes"].GetValue<double>()} {after["leftMinutes"].GetValue<double>()} {after["overageMinutes"].GetValue<double>()}";

    private static string Line(string agreementId, string date, AgreementBalanceSnapshot after)
        => after is null
            ? $"{agreementId} {date} none"
            : $"{agreementId} {date} {after.PeriodStart:yyyy-MM-dd} {after.PeriodEnd:yyyy-MM-dd} {after.CoveredMinutes} {after.UsedMinutes} {after.LeftMinutes} {after.OverageMinutes}";

    private static Task<AgreementEntitlementsReport> RunAsync(CalendarTestHarness harness)
        => harness.RunAsync(services => services.GetRequiredService<AgreementEntitlementsStep>().RunAsync(AgreementFixtures.MigrationNow, providers: [AgreementFixtures.MigrationUsageProvider()], cancellationToken: TestContext.Current.CancellationToken));

    private static async Task<CalendarTestHarness> CreateHarnessAsync()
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
            },
            AgreementsIndexSchema.CreateAsync,
            [new AgreementIndexProvider()],
            [AgreementsConstants.CollectionName]);

        await harness.RunAsync(async services =>
        {
            var store = services.GetRequiredService<ICatalog<Agreement>>();

            foreach (var agreement in AgreementFixtures.MigrationAgreements())
            {
                await store.CreateAsync(agreement, TestContext.Current.CancellationToken);
            }
        });

        return harness;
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
