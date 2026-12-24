using CrestApps.Core;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TimeTracker.Approvals.Projects;
using CrestApps.OrchardCore.TimeTracker.Approvals.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.TimeTracker;

/// <summary>
/// The cover of time charged to an agreement reads the agreement's kind and its entitlements: a fixed price and a
/// per-incident agreement bill no time, a retainer is drawn by the time posted under it, time no module counts against
/// an Hours entitlement is billed, and project task time is counted against the hours of the agreement it is charged to.
/// </summary>
public sealed class AgreementTimeCoverageTests
{
    private static readonly DateTime _nine = new(2026, 12, 1, 14, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task FixedPrice_CoversAllTime()
    {
        // Arrange
        var provider = Provider(new Agreement { ItemId = "agr", Kind = AgreementKinds.FixedPrice, StartDate = new DateOnly(2026, 1, 1) });

        // Act
        var cover = await provider.GetCoverageAsync(Ref("agr"), [Entry("e1", _nine, 60, 150m)], TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(TimeCoverageKind.Unlimited, cover.Kind);
    }

    [Fact]
    public async Task PerIncident_CoversAllTime()
    {
        // Arrange
        var provider = Provider(new Agreement
        {
            ItemId = "agr",
            Kind = AgreementKinds.PerIncident,
            StartDate = new DateOnly(2026, 1, 1),
            Entitlements = [new AgreementEntitlement { Id = "inc", Kind = EntitlementKind.Incidents, Amount = 10, Period = EntitlementPeriod.Month }],
        });

        // Act
        var cover = await provider.GetCoverageAsync(Ref("agr"), [Entry("e1", _nine, 60, 150m)], TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(TimeCoverageKind.Unlimited, cover.Kind);
    }

    [Fact]
    public async Task Hours_TimeNoModuleCounts_IsBilled()
    {
        // Arrange: 10 hours a month, and an entry no usage provider reports.
        var provider = Provider(new Agreement
        {
            ItemId = "agr",
            Kind = AgreementKinds.BlockHours,
            StartDate = new DateOnly(2026, 1, 1),
            Entitlements = [new AgreementEntitlement { Id = "hrs", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month }],
        });

        // Act
        var cover = await provider.GetCoverageAsync(Ref("agr"), [Entry("e1", _nine, 60, 150m)], TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(TimeCoverageKind.Hours, cover.Kind);
        Assert.Equal(0, cover.CoveredMinutes.GetValueOrDefault("e1"));
    }

    [Fact]
    public async Task Retainer_IsDrawnByTheTimePostedUnderIt()
    {
        // Arrange: a 300.00 monthly retainer; 90 minutes at 150.00 (225.00) were posted before; 60 more minutes now.
        var agreement = new Agreement
        {
            ItemId = "agr",
            Kind = AgreementKinds.Retainer,
            Currency = "USD",
            StartDate = new DateOnly(2026, 1, 1),
            Entitlements = [new AgreementEntitlement { Id = "ret", Kind = EntitlementKind.Money, Amount = 300m, Period = EntitlementPeriod.Month }],
        };
        var posted = Entry("e1", _nine, 90, 150m);
        posted.ApprovalState = TimeEntryApprovalState.Posted;
        var tracker = new Mock<ITimeTrackerService>();
        tracker.Setup(service => service.ListAsync(It.IsAny<TimeEntryQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((TimeEntryQuery query, CancellationToken _) => query.ApprovalState == TimeEntryApprovalState.Posted ? [posted] : []);
        var provider = Provider(agreement, new TimeAgreementUsageProvider(new ServiceCollection().AddSingleton(tracker.Object).BuildServiceProvider()));
        var now = Entry("e2", _nine.AddDays(1), 60, 150m);

        // Act
        var cover = await provider.GetCoverageAsync(Ref("agr"), [now], TestContext.Current.CancellationToken);
        var again = await provider.GetCoverageAsync(Ref("agr"), [posted], TestContext.Current.CancellationToken);

        // Assert: 75.00 is left, which buys 30 minutes; the posted entry stays covered in full.
        Assert.Equal(TimeCoverageKind.Hours, cover.Kind);
        Assert.Equal(30, cover.CoveredMinutes["e2"]);
        Assert.Equal(90, again.CoveredMinutes["e1"]);
    }

    [Fact]
    public async Task ProjectTime_IsCountedAgainstTheAgreementHours()
    {
        // Arrange: 60 minutes on a project task charged to an agreement with 45 minutes a month.
        await using var kit = await TimeApprovalKit.CreateAsync();
        var added = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().AddAsync(new TimeEntry
        {
            ItemId = "e1",
            UserId = TimeApprovalKit.UserId,
            UserName = "Ana",
            StageId = kit.Billable.ItemId,
            StartUtc = _nine,
            EndUtc = _nine.AddMinutes(60),
            Source = "ProjectTask",
            SourceRef = "ProjectTask:task-1",
            ChargedTo = Ref("agr"),
        }, "manager", "Logged after the fact."));
        var agreement = new Agreement
        {
            ItemId = "agr",
            Kind = AgreementKinds.BlockHours,
            StartDate = new DateOnly(2026, 1, 1),
            Entitlements = [new AgreementEntitlement { Id = "hrs", Kind = EntitlementKind.Hours, Amount = 45, Period = EntitlementPeriod.Month }],
        };

        var versions = new Mock<IAgreementVersionService>();
        versions.Setup(service => service.ListIdsAsync(It.IsAny<Agreement>(), It.IsAny<CancellationToken>())).ReturnsAsync(["agr"]);

        // Act
        var (usage, cover) = await kit.Harness.RunAsync(async services =>
        {
            var project = ActivatorUtilities.CreateInstance<ProjectTimeAgreementUsageProvider>(services, versions.Object);
            var listed = await project.ListAsync(agreement, _nine.AddDays(-1), _nine.AddDays(1), TestContext.Current.CancellationToken);
            var entry = await services.GetRequiredService<ITimeTrackerService>().FindAsync("e1");

            return (listed, await Provider(agreement, project).GetCoverageAsync(Ref("agr"), [entry], TestContext.Current.CancellationToken));
        }, commit: false);

        // Assert: the 15 minutes over the month's hours are the agreement's too. Agreement Billing bills them once the month
        // is over, so posting the time bills none of it.
        Assert.True(added.Succeeded, string.Join(" ", added.Errors));
        Assert.Equal(60d, Assert.Single(usage).Minutes);
        Assert.Equal("e1", usage[0].EntryId);
        Assert.Equal(60, cover.CoveredMinutes["e1"]);
    }

    [Fact]
    public async Task Hours_TimeAgreementBillingKeeps_IsNotBilledByPosting()
    {
        // Arrange: time after the agreement's last day, which no balance counts but which waits for a renewal.
        var coverage = new Mock<IBillableCoverage>();
        coverage.Setup(service => service.IsCoveredAsync(It.IsAny<BillableCandidate>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((BillableCandidate candidate, CancellationToken _) => candidate.Id == "e1");
        var provider = Provider(
            new Agreement
            {
                ItemId = "agr",
                Kind = AgreementKinds.BlockHours,
                StartDate = new DateOnly(2026, 1, 1),
                EndDate = new DateOnly(2026, 11, 30),
                Entitlements = [new AgreementEntitlement { Id = "hrs", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month }],
            },
            [coverage.Object]);

        // Act
        var cover = await provider.GetCoverageAsync(Ref("agr"), [Entry("e1", _nine, 60, 150m), Entry("e2", _nine, 30, 150m)], TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(60, cover.CoveredMinutes["e1"]);
        Assert.Equal(0, cover.CoveredMinutes.GetValueOrDefault("e2"));
    }

    private static AgreementTimeCoverageProvider Provider(Agreement agreement, params IAgreementUsageProvider[] usage)
        => Provider(agreement, [], usage);

    private static AgreementTimeCoverageProvider Provider(Agreement agreement, IBillableCoverage[] coverages, params IAgreementUsageProvider[] usage)
    {
        agreement.TimeZoneId ??= "America/New_York";

        var manager = new Mock<IAgreementManager>();
        manager.Setup(value => value.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((string id, CancellationToken _) => id == agreement.ItemId ? agreement : null);
        var balances = new AgreementBalanceService(null, new AgreementStore(null), usage, Mock.Of<IClock>(clock => clock.UtcNow == _nine.AddDays(5)), NullLogger<AgreementBalanceService>.Instance);

        return new AgreementTimeCoverageProvider(manager.Object, balances, coverages);
    }

    private static RecordRef Ref(string id)
        => new(AgreementsConstants.RecordKind, id);

    private static TimeEntry Entry(string id, DateTime start, int minutes, decimal rate)
    {
        var entry = new TimeEntry
        {
            ItemId = id,
            UserId = TimeApprovalKit.UserId,
            StartUtc = start,
            EndUtc = start.AddMinutes(minutes),
            SourceRef = "Ticket:t-" + id,
            ChargedTo = Ref("agr"),
        };

        entry.Put(new RateSnapshot { BillRate = rate, Currency = "USD" });

        return entry;
    }
}
