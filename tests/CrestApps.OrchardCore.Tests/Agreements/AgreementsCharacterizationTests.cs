using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tickets.Agreements;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// Pins how agreements behave before WP06 changes them (WP06-T01), against the "before" values of the golden migration
/// fixture in <c>tests/fixtures/psa/agreements/migration/</c>, which its author computed from a transcription of today's
/// code: the balance of every agreement on the checked days (a block over the agreement, a calendar month for an
/// allowance, each entry rounded up after rounding to six decimals, an open block counting up to a minute past now), and
/// the agreement a new ticket takes (the earliest agreement in force whose ticket terms cover its desk and type).
/// </summary>
public sealed class AgreementsCharacterizationTests
{
    [Fact]
    public async Task TodaysBalances_MatchTheMigrationFixturesBeforeValues()
    {
        // Arrange
        var agreements = AgreementFixtures.MigrationAgreements().ToDictionary(agreement => agreement.ItemId, StringComparer.Ordinal);
        var checks = AgreementFixtures.MigrationReport["entitlements"]["balances"].AsArray();
        var clock = Mock.Of<IClock>(value => value.UtcNow == AgreementFixtures.MigrationNow);
        var service = new AgreementBalanceService(null, new AgreementStore(null), [AgreementFixtures.MigrationUsageProvider()], clock, NullLogger<AgreementBalanceService>.Instance);

        foreach (var check in checks)
        {
            var agreement = agreements[check["agreement"].GetValue<string>()];
            var date = AgreementFixtures.Date(check["date"]);
            var before = check["before"];

            // Act
            var balance = await service.GetBalanceAsync(agreement, date, TestContext.Current.CancellationToken);

            // Assert
            if (before is null)
            {
                Assert.Null(balance);

                continue;
            }

            var label = $"{agreement.ItemId} {date}";
            Assert.True(balance is not null, label);
            Assert.Equal(AgreementFixtures.Date(before["periodStart"]), balance.PeriodStart);
            Assert.Equal(AgreementFixtures.Date(before["periodEnd"]), balance.PeriodEnd);
            Assert.Equal((label, before["coveredMinutes"].GetValue<double>()), (label, balance.CoveredMinutes));
            Assert.Equal((label, before["usedMinutes"].GetValue<double>()), (label, balance.UsedMinutes));
            Assert.Equal((label, before["leftMinutes"].GetValue<double>()), (label, balance.LeftMinutes));
            Assert.Equal((label, before["overageMinutes"].GetValue<double>()), (label, balance.OverageMinutes));
        }

        // The checks of the agreements the step migrated; the two without hours (agr-m08, agr-m09) are not compared.
        Assert.Equal(15, checks.Count);
    }

    [Fact]
    public async Task TodaysNewTicketAgreement_MatchesTheMigrationFixturesBeforeValues()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var probes = AgreementFixtures.MigrationInput["coverageProbes"].AsArray();
        var expected = AgreementFixtures.MigrationReport["coverage"]["probes"].AsArray()
            .ToDictionary(probe => probe["probe"].GetValue<string>(), probe => probe["before"]?.GetValue<string>(), StringComparer.Ordinal);

        // Act
        var found = await harness.RunAsync(async services =>
        {
            var resolver = new TicketAgreementResolver(services.GetRequiredService<IAgreementBalanceService>(), services.GetRequiredService<IAgreementManager>());
            var result = new Dictionary<string, string>(StringComparer.Ordinal);

            foreach (var probe in probes)
            {
                var info = await resolver.FindForNewTicketAsync(probe["account"].GetValue<string>(), probe["desk"].GetValue<string>(), probe["ticketType"].GetValue<string>(), TestContext.Current.CancellationToken);
                result[probe["id"].GetValue<string>()] = info?.AgreementId;
            }

            return result;
        }, commit: false);

        // Assert
        Assert.Equal(expected.OrderBy(pair => pair.Key, StringComparer.Ordinal), found.OrderBy(pair => pair.Key, StringComparer.Ordinal));
    }

    [Fact]
    public async Task AnOpenBlock_CountsTimeUpToAMinutePastNow_AndRoundsAfterSixDecimals()
    {
        // Arrange (an open block rounding to 15: 30.0000004 minutes counts 30; an entry a minute from now counts, one
        // two minutes from now doesn't)
        var now = new DateTime(2026, 11, 16, 17, 0, 0, DateTimeKind.Utc);
        var agreement = new Agreement
        {
            ItemId = "block",
            Status = AgreementStatus.Active,
            StartDate = new DateOnly(2026, 1, 1),
            TimeZoneId = "America/New_York",
            Hours = new AgreementHours { Kind = AgreementHoursKind.Block, Hours = 1, RoundingMinutes = 15 },
        };
        var provider = new Mock<IAgreementUsageProvider>();
        provider.SetupGet(value => value.Name).Returns("Test");
        provider.Setup(value => value.ListAsync(agreement, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new AgreementUsage { StartUtc = now.AddDays(-1), Minutes = 30.0000004 },
                new AgreementUsage { StartUtc = now.AddSeconds(30), Minutes = 10 },
                new AgreementUsage { StartUtc = now.AddMinutes(2), Minutes = 10 },
            ]);
        var service = new AgreementBalanceService(null, new AgreementStore(null), [provider.Object], Mock.Of<IClock>(value => value.UtcNow == now), NullLogger<AgreementBalanceService>.Instance);

        // Act
        var balance = await service.GetBalanceAsync(agreement, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([30d, 15d], balance.Entries.Select(entry => entry.RoundedMinutes));
        Assert.Equal(45, balance.UsedMinutes);
        Assert.Null(balance.PeriodEnd);
    }

    private static async Task<CalendarTestHarness> CreateHarnessAsync()
    {
        var harness = await CalendarTestHarness.CreateAsync(
            services =>
            {
                services.AddAgreementsCore();
                services.AddScoped<ICatalogEntryHandler<AgreementType>, AgreementTypeHandler>();
                services.AddScoped<ICatalogEntryHandler<AgreementAmendment>, AgreementAmendmentHandler>();
                services.AddSingleton(Mock.Of<IClock>(value => value.UtcNow == AgreementFixtures.MigrationNow));
                services.AddSingleton(AgreementFixtures.MigrationUsageProvider());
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
}
