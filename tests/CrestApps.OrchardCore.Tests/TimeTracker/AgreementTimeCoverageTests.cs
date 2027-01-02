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

    // Billing review lists a charge under its customer, never under the agreement it was done for.
    [Fact]
    public async Task TheCustomer_IsTheAgreementsAccount_NotNamedAfterTheAgreement()
    {
        // Arrange
        var provider = Provider(new Agreement { ItemId = "agr", Name = "Managed services", AccountId = "acc-1", Kind = AgreementKinds.TimeAndMaterials, StartDate = new DateOnly(2026, 1, 1) });

        // Act
        var cover = await provider.GetCoverageAsync(Ref("agr"), [Entry("e1", _nine, 60, 150m)], TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(new RecordRef("Account", "acc-1"), cover.Party);
        Assert.Null(cover.PartyName);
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
        var provider = Provider(agreement, new TimeAgreementUsageProvider(
            new Lazy<ITimeTrackerService>(new ServiceCollection().AddSingleton(tracker.Object).AddSingleton(OneVersion()).BuildServiceProvider().GetRequiredService<ITimeTrackerService>),
            new Lazy<IAgreementVersionService>(new ServiceCollection().AddSingleton(tracker.Object).AddSingleton(OneVersion()).BuildServiceProvider().GetRequiredService<IAgreementVersionService>)));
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
    public async Task ProjectTimeNotBilledByTime_UsesNoAgreementHours()
    {
        // Arrange: an hour on a task of a project that isn't billed by time, such as a fixed-price one.
        var rule = new Mock<ITimeEntryBillingRule>();
        rule.Setup(value => value.IsBillableAsync(It.IsAny<TimeEntry>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((TimeEntry entry, CancellationToken _) => entry.SourceRef != "ProjectTask:fixed");

        await using var kit = await TimeApprovalKit.CreateAsync(configure: services => services.AddSingleton(rule.Object));

        foreach (var (id, task, hours) in new[] { ("e1", "fixed", 0), ("e2", "hourly", 1) })
        {
            var added = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().AddAsync(new TimeEntry
            {
                ItemId = id,
                UserId = TimeApprovalKit.UserId,
                UserName = "Ana",
                StageId = kit.Billable.ItemId,
                StartUtc = _nine.AddHours(hours),
                EndUtc = _nine.AddHours(hours + 1),
                Source = "ProjectTask",
                SourceRef = "ProjectTask:" + task,
                ChargedTo = Ref("agr"),
            }, "manager", "Logged after the fact."));

            Assert.True(added.Succeeded, string.Join(" ", added.Errors));
        }

        var versions = new Mock<IAgreementVersionService>();
        versions.Setup(service => service.ListIdsAsync(It.IsAny<Agreement>(), It.IsAny<CancellationToken>())).ReturnsAsync(["agr"]);

        // Act
        var usage = await kit.Harness.RunAsync(
            services => ActivatorUtilities.CreateInstance<ProjectTimeAgreementUsageProvider>(services, versions.Object)
                .ListAsync(new Agreement { ItemId = "agr", Kind = AgreementKinds.BlockHours }, _nine.AddDays(-1), _nine.AddDays(1), TestContext.Current.CancellationToken),
            commit: false);

        // Assert
        Assert.Equal("e2", Assert.Single(usage).EntryId);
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

    [Theory]
    [InlineData(AgreementKinds.TimeAndMaterials)]
    [InlineData(AgreementKinds.Retainer)]
    public async Task TimeTheRenewalsHoursCount_IsNotBilledUnderTheOldVersion(string kind)
    {
        // Arrange: the old version has no hours; its renewal's hours count one of the two entries still charged to it.
        var coverage = new Mock<IBillableCoverage>();
        coverage.Setup(value => value.IsCoveredAsync(It.Is<BillableCandidate>(candidate => candidate.Id == "after"), It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var provider = Provider(new Agreement
        {
            ItemId = "agr",
            Kind = kind,
            Currency = "USD",
            StartDate = new DateOnly(2026, 1, 1),
            Entitlements = kind == AgreementKinds.Retainer ? [new AgreementEntitlement { Id = "ret", Kind = EntitlementKind.Money, Amount = 0m, Period = EntitlementPeriod.Month }] : [],
        }, [coverage.Object]);

        // Act
        var cover = await provider.GetCoverageAsync(Ref("agr"), [Entry("before", _nine, 60, 150m), Entry("after", _nine.AddDays(1), 45, 150m)], TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(TimeCoverageKind.Hours, cover.Kind);
        Assert.Equal(0, cover.CoveredMinutes.GetValueOrDefault("before"));
        Assert.Equal(45, cover.CoveredMinutes["after"]);
    }

    [Fact]
    public async Task Hours_OfAClosedPeriod_AreCoveredInFull_LateOnesToo()
    {
        // Arrange: 90 minutes a month. November closed with 60 and 60 minutes counted, 30 of them over; 60 more were logged
        // for it since, which December gives. The clock is 6 December.
        var agreement = Block(90);
        var november = new DateTime(2026, 11, 10, 14, 0, 0, DateTimeKind.Utc);
        TimeEntry[] entries = [Entry("e1", november, 60, 150m), Entry("e2", november.AddDays(1), 60, 150m), Entry("late", november.AddDays(2), 60, 150m)];

        agreement.ClosedPeriods =
        [
            new AgreementClosedPeriod
            {
                Id = "nov",
                EntitlementId = "hrs",
                Kind = EntitlementKind.Hours,
                Period = EntitlementPeriod.Month,
                Start = new DateOnly(2026, 11, 1),
                End = new DateOnly(2026, 11, 30),
                Allowance = 90m,
                Used = 120m,
                FromAllowance = 90m,
                Overage = 30m,
                ClosedUtc = new DateTime(2026, 12, 4, 6, 0, 0, DateTimeKind.Utc),
                Counted = [.. entries.Take(2).Select(entry => new AgreementCountedUsage { Source = "Listed", EntryId = entry.ItemId, SourceRef = entry.SourceRef, UserId = entry.UserId, StartUtc = entry.StartUtc, Amount = 60m })],
            },
        ];
        agreement.StartDate = new DateOnly(2026, 11, 1);
        var provider = Provider(agreement, new ListedUsage(entries));

        // Act
        var cover = await provider.GetCoverageAsync(Ref("agr"), entries, TestContext.Current.CancellationToken);

        // Assert: Agreement Billing bills the 30 minutes over, posting never does.
        Assert.Equal((60, 60, 60), (cover.CoveredMinutes["e1"], cover.CoveredMinutes["e2"], cover.CoveredMinutes["late"]));
    }

    private static Agreement Block(decimal minutes)
        => new()
        {
            ItemId = "agr",
            Kind = AgreementKinds.BlockHours,
            StartDate = new DateOnly(2026, 1, 1),
            Entitlements = [new AgreementEntitlement { Id = "hrs", Kind = EntitlementKind.Hours, Amount = minutes, Period = EntitlementPeriod.Month }],
        };

    private static IAgreementVersionService OneVersion()
    {
        var versions = new Mock<IAgreementVersionService>();
        versions.Setup(service => service.ListIdsAsync(It.IsAny<Agreement>(), It.IsAny<CancellationToken>())).ReturnsAsync((Agreement agreement, CancellationToken _) => [agreement.ItemId]);

        return versions.Object;
    }

    private sealed class ListedUsage(params TimeEntry[] entries) : IAgreementUsageProvider
    {
        public string Name => "Listed";

        public Task<IReadOnlyList<AgreementUsage>> ListAsync(Agreement agreement, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<AgreementUsage>>([.. entries.Select(entry => new AgreementUsage
            {
                Source = Name,
                EntryId = entry.ItemId,
                SourceRef = entry.SourceRef,
                UserId = entry.UserId,
                StartUtc = entry.StartUtc,
                Minutes = (entry.EndUtc.Value - entry.StartUtc).TotalMinutes,
            })]);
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
