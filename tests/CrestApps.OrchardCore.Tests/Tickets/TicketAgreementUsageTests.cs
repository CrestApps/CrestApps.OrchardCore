using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Agreements;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.TimeTracker;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Core.Indexes;
using CrestApps.OrchardCore.TimeTracker.Core.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Notifications;
using OrchardCore.Users;
using OrchardCore.Users.Services;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Tickets;

/// <summary>
/// Tickets on agreements: the billable time logged on an agreement's tickets counts against its hours (not the time in a
/// desk's stage for time not billed, nor a ticket marked no charge); a new ticket takes the earliest agreement in force
/// whose ticket terms cover its desk and type until the coverage rules are verified; time logged after a renewal counts
/// against the renewal; and the account's manager is told when the hours pass a share.
/// </summary>
public sealed class TicketAgreementUsageTests
{
    private static readonly DateTime _day = CalendarTestHarness.Now.Date;

    [Fact]
    public async Task TheBillableTimeOnAnAgreementsTickets_CountsAgainstIt()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var (billed, notBilled) = await harness.RunAsync<(string, string)>(async services =>
        {
            var stages = services.GetRequiredService<TimeStageManager>();
            var first = await stages.NewAsync();
            first.Name = "Tickets";
            await stages.CreateAsync(first);
            var second = await stages.NewAsync();
            second.Name = "Tickets, not billed";
            await stages.CreateAsync(second);

            var support = (await services.GetRequiredService<ICatalog<TicketDesk>>().GetAllAsync()).Single(desk => desk.ItemId == "support");
            support.Put(new TicketDeskTimeSettings { StageId = first.ItemId, NotBilledStageId = second.ItemId });

            var session = services.GetRequiredService<ISession>();
            await session.SaveAsync(Ticket("a1", "gold", null));
            await session.SaveAsync(Ticket("a2", "gold", TicketBillingType.NoCharge));
            await session.SaveAsync(Ticket("a3", null, null));

            return (first.ItemId, second.ItemId);
        });
        await harness.RunAsync(async services =>
        {
            var tracker = services.GetRequiredService<ITimeTrackerService>();

            foreach (var (ticket, stage, from, to) in new[] { ("a1", billed, 1.0, 2.0), ("a1", notBilled, 2.0, 2.5), ("a2", billed, 3.0, 3.75), ("a3", billed, 4.0, 5.0) })
            {
                var result = await tracker.AddAsync(new TimeEntry { UserId = "ana", UserName = "Ana", StageId = stage, StartUtc = _day.AddHours(from), EndUtc = _day.AddHours(to), Source = TimeTrackerConstants.Sources.Ticket, SourceRef = TicketTime.SourceRefOf(ticket) }, "ana", null);
                Assert.True(result.Succeeded, string.Join(" ", result.Errors));
            }

            return true;
        });

        // Act
        var usage = await harness.RunAsync(services => ActivatorUtilities.CreateInstance<TicketAgreementUsageProvider>(services)
            .ListAsync(new Agreement { ItemId = "gold" }, _day, _day.AddDays(1)), commit: false);

        // Assert
        var entry = Assert.Single(usage);
        Assert.Equal(60, entry.Minutes);
        Assert.Equal("a1 a1", entry.Description);
    }

    // As time logged before its agreement was active: a person billed it, so the agreement doesn't count it as well.
    [Fact]
    public async Task TimeOnAnInvoice_DoesntUseTheHours_UntilTheInvoiceLetsItGo()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var stageId = await harness.RunAsync(async services =>
        {
            var stage = await AddTicketStageAsync(services);
            await services.GetRequiredService<ISession>().SaveAsync(Ticket("a1", "gold", null));

            return stage;
        });
        await LogAsync(harness, "a1", stageId, 1.0, 2.0);
        await LogAsync(harness, "a1", stageId, 3.0, 3.5);
        var id = (await harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().ListAsync(new TimeEntryQuery { SourceRef = TicketTime.SourceRefOf("a1") }), commit: false)).MinBy(entry => entry.StartUtc).ItemId;

        // Act
        await harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().SetBilledAsync(id, "invoice-1", "line-1"));
        var billed = await MinutesAsync();
        await harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().SetBilledAsync(id, null, null));
        var released = await MinutesAsync();

        // Assert
        Assert.Equal([30], billed);
        Assert.Equal([60, 30], released);

        async Task<IEnumerable<double>> MinutesAsync()
            => (await harness.RunAsync(services => ActivatorUtilities.CreateInstance<TicketAgreementUsageProvider>(services).ListAsync(new Agreement { ItemId = "gold" }, _day, _day.AddDays(1)), commit: false)).OrderBy(entry => entry.StartUtc).Select(entry => entry.Minutes);
    }

    [Fact]
    public async Task TicketTimeThatABreakSplits_IsReportedAsOneEntry()
    {
        // Arrange: two hours on a ticket, with a manager's half an hour and, later, a quarter put inside them.
        await using var harness = await CreateAsync();
        var stageId = await harness.RunAsync(async services =>
        {
            var stage = await AddTicketStageAsync(services);
            await services.GetRequiredService<ISession>().SaveAsync(Ticket("a1", "gold", null));

            return stage;
        });
        await LogAsync(harness, "a1", stageId, 1.0, 3.0);
        await InsertAsync(1.5, 2.0);
        await InsertAsync(2.5, 2.75);

        // Act
        var (usage, entries) = await harness.RunAsync(async services => (
            await ActivatorUtilities.CreateInstance<TicketAgreementUsageProvider>(services).ListAsync(new Agreement { ItemId = "gold" }, _day, _day.AddDays(1)),
            await services.GetRequiredService<ITimeTrackerService>().ListAsync(new TimeEntryQuery { SourceRef = TicketTime.SourceRefOf("a1") })), commit: false);

        // Assert
        Assert.Equal([30.0, 30.0, 15.0], usage.OrderBy(entry => entry.StartUtc).Select(entry => entry.Minutes));
        Assert.Equal(entries.MinBy(entry => entry.StartUtc).ItemId, Assert.Single(usage.Select(entry => entry.EntryId).Distinct()));

        async Task InsertAsync(double from, double to)
        {
            var result = await harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().InsertAsync(new TimeEntry { UserId = "ana", UserName = "Ana", StageId = stageId, StartUtc = _day.AddHours(from), EndUtc = _day.AddHours(to), Source = TimeTrackerConstants.Sources.Manager }, "ana", "Break"));
            Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        }
    }

    [Fact]
    public async Task ChangingATicketsAgreement_LeavesItsPastTimeOnTheOldAgreement()
    {
        // Arrange: an hour on a1 under Gold, then a1 moves to Silver and half an hour more is logged.
        await using var harness = await CreateAsync();
        var stageId = await harness.RunAsync(async services =>
        {
            var stage = await AddTicketStageAsync(services);
            await services.GetRequiredService<ISession>().SaveAsync(Ticket("a1", "gold", null));

            return stage;
        });
        await LogAsync(harness, "a1", stageId, 1.0, 2.0);
        await harness.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();
            var ticket = await session.Query<ContentItem, TicketIndex>(index => index.ContentItemId == "a1").FirstOrDefaultAsync();
            ticket.Alter<TicketPart>(part => part.AgreementId = "silver");
            await session.SaveAsync(ticket);

            return true;
        });
        await LogAsync(harness, "a1", stageId, 3.0, 3.5);
        var gold = new Agreement { ItemId = "gold", AccountId = "contoso", StartDate = DateOnly.FromDateTime(_day), Hours = new AgreementHours { Kind = AgreementHoursKind.Block, Hours = 10 } };
        var silver = new Agreement { ItemId = "silver", AccountId = "contoso", StartDate = DateOnly.FromDateTime(_day), Hours = new AgreementHours { Kind = AgreementHoursKind.Block, Hours = 10 } };

        // Act (the balance is what the account's Agreements tab, the ticket's Agreement card and the agreement reports read)
        var (goldUsage, silverUsage, goldBalance, silverBalance, charged) = await harness.RunAsync(async services =>
        {
            var provider = ActivatorUtilities.CreateInstance<TicketAgreementUsageProvider>(services);
            var balances = new AgreementBalanceService(services.GetRequiredService<ISession>(), null, [provider], services.GetRequiredService<global::OrchardCore.Modules.IClock>(), NullLogger<AgreementBalanceService>.Instance);
            var entries = await services.GetRequiredService<ITimeTrackerService>().ListAsync(new TimeEntryQuery { SourceRef = TicketTime.SourceRefOf("a1") });

            return (
                await provider.ListAsync(gold, _day, _day.AddDays(1)),
                await provider.ListAsync(silver, _day, _day.AddDays(1)),
                await balances.GetBalanceAsync(gold),
                await balances.GetBalanceAsync(silver),
                entries.Select(entry => entry.ChargedTo).ToList());
        }, commit: false);

        // Assert
        Assert.Equal(60, Assert.Single(goldUsage).Minutes);
        Assert.Equal(30, Assert.Single(silverUsage).Minutes);
        Assert.Equal(60, goldBalance.UsedMinutes);
        Assert.Equal(30, silverBalance.UsedMinutes);
        Assert.Equal([new RecordRef(AgreementsConstants.RecordKind, "gold"), new RecordRef(AgreementsConstants.RecordKind, "silver")], charged);
    }

    [Fact]
    public async Task TheUpgradeStep_ChargesTimeLoggedBeforeEntriesRememberedIt_ToTheTicketsAgreement()
    {
        // Arrange: time logged before entries remembered their agreement (on a ticket with one, and one without).
        await using var harness = await CreateAsync();
        var stageId = await harness.RunAsync(async services =>
        {
            var stage = await AddTicketStageAsync(services);
            var session = services.GetRequiredService<ISession>();
            await session.SaveAsync(Ticket("a1", "gold", null));
            await session.SaveAsync(Ticket("a3", null, null));

            return stage;
        });
        await LogAsync(harness, "a1", stageId, 1.0, 2.0);
        await LogAsync(harness, "a3", stageId, 2.0, 3.0);
        await harness.RunAsync(async services =>
        {
            var store = services.GetRequiredService<TimeEntryStore>();

            foreach (var entry in await services.GetRequiredService<ITimeTrackerService>().ListAsync(new TimeEntryQuery { Source = TimeTrackerConstants.Sources.Ticket }))
            {
                entry.ChargedTo = default;
                await store.UpdateAsync(entry);
            }

            return true;
        });

        // Act
        var done = await harness.RunAsync(services => ActivatorUtilities.CreateInstance<TimeEntryChargeStep>(services).RunAsync(new ResumableStepContext()));
        var charged = await harness.RunAsync(async services => (await services.GetRequiredService<ITimeTrackerService>().ListAsync(new TimeEntryQuery { Source = TimeTrackerConstants.Sources.Ticket }))
            .ToDictionary(entry => entry.SourceRef, entry => entry.ChargedTo), commit: false);

        // Assert
        Assert.True(done);
        Assert.Equal(new RecordRef(AgreementsConstants.RecordKind, "gold"), charged[TicketTime.SourceRefOf("a1")]);
        Assert.True(charged[TicketTime.SourceRefOf("a3")].IsEmpty);
    }

    [Fact]
    public async Task ANewTicket_TakesTheEarliestAgreementWhoseTermsCoverIt()
    {
        // Arrange (a field-service agreement without ticket terms; one for the IT desk only; one for every desk)
        var withoutTerms = new Agreement { ItemId = "visits", Name = "Visits", AccountId = "contoso", StartDate = new DateOnly(2026, 1, 1) };
        var itOnly = new Agreement { ItemId = "it", Name = "IT", AccountId = "contoso", StartDate = new DateOnly(2026, 2, 1) };
        itOnly.Put(new TicketAgreementTerms { DeskIds = ["it"] });
        var every = new Agreement { ItemId = "every", Name = "Support", AccountId = "contoso", StartDate = new DateOnly(2026, 3, 1) };
        every.Put(new TicketAgreementTerms { ServiceLevelPolicyId = "gold-policy" });
        var balances = new Mock<IAgreementBalanceService>();
        balances.Setup(service => service.ListInForceAsync("contoso", It.IsAny<DateOnly?>(), It.IsAny<CancellationToken>())).ReturnsAsync([withoutTerms, itOnly, every]);
        var resolver = new TicketAgreementResolver(balances.Object, Mock.Of<IAgreementManager>());

        // Act
        var onSupport = await resolver.FindForNewTicketAsync("contoso", "support", "Ticket", TestContext.Current.CancellationToken);
        var onIt = await resolver.FindForNewTicketAsync("contoso", "it", "Ticket", TestContext.Current.CancellationToken);
        var listed = await resolver.ListForAccountAsync("contoso", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(("every", "gold-policy"), (onSupport.AgreementId, onSupport.ServiceLevelPolicyId));
        Assert.Equal("it", onIt.AgreementId);
        Assert.Equal(["visits", "it", "every"], listed.Select(agreement => agreement.AgreementId));
    }

    [Fact]
    public async Task AnAgreementWithoutTicketTerms_IsStillTheTicketsAgreement()
    {
        // Arrange (a catch-all agreement: the coverage service gives it to tickets, and the planning card saves it back)
        var agreement = new Agreement { ItemId = "tm", Number = "SA-00001", Name = "Time and materials", AccountId = "contoso" };
        var agreements = new Mock<IAgreementManager>();
        agreements.Setup(manager => manager.FindByIdAsync("tm", It.IsAny<CancellationToken>())).ReturnsAsync(agreement);
        var resolver = new TicketAgreementResolver(Mock.Of<IAgreementBalanceService>(), agreements.Object);

        // Act
        var found = await resolver.FindAsync("tm", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(("tm", (string)null), (found?.AgreementId, found?.ServiceLevelPolicyId));
    }

    [Fact]
    public async Task BeforeTheCoverageStepIsVerified_ANewTicketTakesTheEarliestAgreement_AsBefore()
    {
        // Arrange (the older agreement covers every desk; the newer names the Support desk, so it is more specific)
        var older = new Agreement { ItemId = "older", Name = "Support", AccountId = "contoso", StartDate = new DateOnly(2026, 1, 1) };
        older.Put(new TicketAgreementTerms());
        var newer = new Agreement { ItemId = "newer", Name = "Support desk", AccountId = "contoso", StartDate = new DateOnly(2026, 2, 1) };
        newer.Put(new TicketAgreementTerms { DeskIds = ["support"] });
        var balances = new Mock<IAgreementBalanceService>();
        balances.Setup(service => service.ListInForceAsync("contoso", It.IsAny<DateOnly?>(), It.IsAny<CancellationToken>())).ReturnsAsync([older, newer]);
        var agreements = new Mock<IAgreementManager>();
        agreements.Setup(manager => manager.FindByIdAsync("newer", It.IsAny<CancellationToken>())).ReturnsAsync(newer);
        var coverage = new Mock<IAgreementCoverageService>();
        coverage.Setup(service => service.ResolveAsync(It.IsAny<CoverageRequest>(), It.IsAny<CancellationToken>())).ReturnsAsync(new CoverageDecision { AgreementId = "newer" });
        var state = new Agreements.AgreementEntitlementsStepTests.InMemoryShapeState();
        var clock = new Mock<global::OrchardCore.Modules.ILocalClock>();
        clock.Setup(value => value.ConvertToLocalAsync(It.IsAny<DateTimeOffset>())).Returns((DateTimeOffset utc) => Task.FromResult(utc));
        var services = new ServiceCollection()
            .AddSingleton(balances.Object)
            .AddSingleton(agreements.Object)
            .AddSingleton(coverage.Object)
            .AddSingleton<IAgreementShapeState>(state)
            .AddSingleton(clock.Object)
            .AddSingleton(Mock.Of<global::OrchardCore.Modules.IClock>(value => value.UtcNow == _day))
            .BuildServiceProvider();
        var resolver = ActivatorUtilities.CreateInstance<TicketAgreementResolver>(services);

        // Act
        var before = await resolver.FindForNewTicketAsync("contoso", "support", "Ticket", TestContext.Current.CancellationToken);
        await state.SaveCoverageReportAsync(new AgreementCoverageReport());
        var after = await resolver.FindForNewTicketAsync("contoso", "support", "Ticket", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(("older", "newer"), (before.AgreementId, after.AgreementId));
    }

    [Fact]
    public async Task TimeLoggedAfterItsAgreementWasRenewed_IsChargedToTheRenewal()
    {
        // Arrange: Gold ended two days ago and was renewed twice; the ticket still names Gold.
        await using var harness = await CreateAsync();
        var today = DateOnly.FromDateTime(_day);
        var stageId = await harness.RunAsync(async services =>
        {
            var agreements = services.GetRequiredService<ICatalog<Agreement>>();
            await agreements.CreateAsync(new Agreement { ItemId = "gold", Name = "Gold", Status = AgreementStatus.Renewed, StartDate = today.AddYears(-1), EndDate = today.AddDays(-2), RenewedById = "gold-2" });
            await agreements.CreateAsync(new Agreement { ItemId = "gold-2", Name = "Gold", Status = AgreementStatus.Active, StartDate = today.AddDays(-1), EndDate = today.AddDays(-1), ParentAgreementId = "gold", RenewedById = "gold-3" });
            await agreements.CreateAsync(new Agreement { ItemId = "gold-3", Name = "Gold", Status = AgreementStatus.Active, StartDate = today, ParentAgreementId = "gold-2" });
            await services.GetRequiredService<ISession>().SaveAsync(Ticket("a1", "gold", null));

            return await AddTicketStageAsync(services);
        });

        // Act: an hour before the end, one the day after, one the day after that.
        await LogAsync(harness, "a1", stageId, -26.0, -25.0);
        await LogAsync(harness, "a1", stageId, -2.0, -1.0);
        await LogAsync(harness, "a1", stageId, 1.0, 2.0);
        var charged = await harness.RunAsync(async services => (await services.GetRequiredService<ITimeTrackerService>().ListAsync(new TimeEntryQuery { SourceRef = TicketTime.SourceRefOf("a1") }))
            .OrderBy(entry => entry.StartUtc).Select(entry => entry.ChargedTo.Id).ToList(), commit: false);

        // Assert
        Assert.Equal(["gold", "gold-2", "gold-3"], charged);
    }

    [Fact]
    public async Task WorkOnAnEarlierVersion_CountsInTheVersionOfItsDay()
    {
        // Arrange: Gold ended yesterday and was renewed today; a ticket of Gold is solved today, and an hour of today was
        // logged on it before the renewal was made.
        await using var harness = await CreateAsync();
        var today = DateOnly.FromDateTime(_day);
        var stageId = await harness.RunAsync(async services =>
        {
            var agreements = services.GetRequiredService<ICatalog<Agreement>>();
            await agreements.CreateAsync(new Agreement { ItemId = "gold", Name = "Gold", Status = AgreementStatus.Active, StartDate = today.AddYears(-1), EndDate = today.AddDays(-1) }, TestContext.Current.CancellationToken);
            var ticket = Ticket("a1", "gold", null);
            ticket.Alter<TicketPart>(part => part.SolvedUtc = _day.AddHours(3));
            await services.GetRequiredService<ISession>().SaveAsync(ticket);

            return await AddTicketStageAsync(services);
        });
        await LogAsync(harness, "a1", stageId, 1.0, 2.0);

        // Act
        var renewal = new Agreement
        {
            ItemId = "gold-2",
            StartDate = today,
            ParentAgreementId = "gold",
            Entitlements = [new AgreementEntitlement { Id = "i", Kind = EntitlementKind.Incidents, Amount = 5, Period = EntitlementPeriod.Month }],
        };
        var (time, incidents) = await harness.RunAsync(async services => (
            await ActivatorUtilities.CreateInstance<TicketAgreementUsageProvider>(services).ListAsync(renewal, _day, _day.AddDays(1), TestContext.Current.CancellationToken),
            await ActivatorUtilities.CreateInstance<TicketIncidentUsageProvider>(services).ListAsync(renewal, _day, _day.AddDays(1), TestContext.Current.CancellationToken)), commit: false);

        // Assert
        Assert.Equal(60, Assert.Single(time).Minutes);
        Assert.Equal("a1", Assert.Single(incidents).Description);
    }

    [Fact]
    public async Task ATicketSolvedAgain_IsOneIncident_WhenItWasFirstSolved()
    {
        // Arrange: solved on the first day, and again the day after; another was solved before its first time was kept.
        await using var harness = await CreateAsync();
        await harness.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();
            var again = Ticket("a1", "gold", null);
            again.Alter<TicketPart>(part =>
            {
                part.FirstSolvedUtc = _day.AddHours(3);
                part.SolvedUtc = _day.AddDays(1).AddHours(3);
            });
            await session.SaveAsync(again);
            var earlier = Ticket("a2", "gold", null);
            earlier.Alter<TicketPart>(part => part.SolvedUtc = _day.AddDays(1).AddHours(5));
            await session.SaveAsync(earlier);

            return true;
        });
        var agreement = new Agreement
        {
            ItemId = "gold",
            Entitlements = [new AgreementEntitlement { Id = "i", Kind = EntitlementKind.Incidents, Amount = 5, Period = EntitlementPeriod.Month }],
        };

        // Act
        var (first, second) = await harness.RunAsync(async services =>
        {
            var provider = ActivatorUtilities.CreateInstance<TicketIncidentUsageProvider>(services);

            return (
                await provider.ListAsync(agreement, _day, _day.AddDays(1), TestContext.Current.CancellationToken),
                await provider.ListAsync(agreement, _day.AddDays(1), _day.AddDays(2), TestContext.Current.CancellationToken));
        }, commit: false);

        // Assert
        Assert.Equal(["a1"], first.Select(usage => usage.EntryId));
        Assert.Equal(["a2"], second.Select(usage => usage.EntryId));
    }

    [Fact]
    public async Task ARunningTimer_IsReadUpToTheTimeAsked()
    {
        // Arrange: a timer started at midnight; the clock says noon.
        await using var harness = await CreateAsync();
        var stageId = await harness.RunAsync(async services =>
        {
            await services.GetRequiredService<ISession>().SaveAsync(Ticket("a1", "gold", null));

            return await AddTicketStageAsync(services);
        });
        await harness.RunAsync(async services =>
        {
            await services.GetRequiredService<TimeEntryStore>().CreateAsync(new TimeEntry
            {
                ItemId = "running",
                UserId = "ana",
                UserName = "Ana",
                StageId = stageId,
                StartUtc = _day,
                Source = TimeTrackerConstants.Sources.Ticket,
                SourceRef = TicketTime.SourceRefOf("a1"),
                ChargedTo = new RecordRef(AgreementsConstants.RecordKind, "gold"),
            }, TestContext.Current.CancellationToken);

            return true;
        });

        // Act
        var usage = await harness.RunAsync(services => ActivatorUtilities.CreateInstance<TicketAgreementUsageProvider>(services)
            .ListAsync(new Agreement { ItemId = "gold" }, _day, _day.AddDays(1), _day.AddHours(5), TestContext.Current.CancellationToken), commit: false);

        // Assert
        Assert.Equal(300, Assert.Single(usage).Minutes);
    }

    [Fact]
    public async Task TheAccountsManager_IsToldWhenTheHoursPassAShare()
    {
        // Arrange (Contoso's account team names staff member s1, who signs in as user u1)
        var account = new ContentItem { ContentItemId = "contoso", ContentType = "Account", DisplayText = "Contoso" };
        account.Apply(new AccountTeamPart { OwnerStaffId = "s1" });
        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(manager => manager.GetAsync("contoso", It.IsAny<VersionOptions>())).ReturnsAsync(account);
        var staff = new Mock<IStaffDirectory>();
        staff.Setup(directory => directory.GetAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, StaffMember> { ["s1"] = new StaffMember { ItemId = "s1", UserId = "u1" } });
        var user = Mock.Of<IUser>();
        var users = new Mock<IUserService>();
        users.Setup(service => service.GetUserByUniqueIdAsync("u1")).ReturnsAsync(user);
        var sent = new List<(IUser User, INotificationMessage Message)>();
        var notifications = new Mock<INotificationService>();
        notifications.Setup(service => service.SendAsync(It.IsAny<object>(), It.IsAny<INotificationMessage>(), It.IsAny<CancellationToken>()))
            .Callback((object to, INotificationMessage message, CancellationToken _) => sent.Add(((IUser)to, message)))
            .Returns(Task.FromResult(default(NotificationSendResult)));
        var services = new ServiceCollection().AddSingleton(staff.Object).BuildServiceProvider();
        var notifier = new CrestApps.OrchardCore.Agreements.Services.AgreementAccountManagerNotifier(
            contentManager.Object,
            notifications.Object,
            users.Object,
            services,
            Microsoft.Extensions.Options.Options.Create(new global::OrchardCore.Admin.AdminOptions()),
            new PassThroughStringLocalizer<CrestApps.OrchardCore.Agreements.Services.AgreementAccountManagerNotifier>());
        var agreement = new Agreement { ItemId = "gold", Number = "SA-00001", Name = "Gold support", AccountId = "contoso" };

        // Act
        await notifier.OnHoursUsedAsync(agreement, 80, new AgreementBalance { CoveredMinutes = 600, UsedMinutes = 510 }, TestContext.Current.CancellationToken);

        // Assert
        var (to, message) = Assert.Single(sent);
        Assert.Same(user, to);
        Assert.Equal("Contoso has used 80% of the hours of agreement SA-00001", message.Subject);
        Assert.Equal(AgreementsConstants.NotificationTypes.Hours, message.Type);
        Assert.Equal("gold", message.ReferenceId);
        Assert.Equal("~/Admin/agreements/edit/gold", message.Url);
    }

    private static Task<CalendarTestHarness> CreateAsync(Action<IServiceCollection> configure = null)
        => TicketReportDataSourceTests.CreateAsync(
            services =>
            {
                services.AddTimeTrackerCore();
                services.AddAgreementsCore();
                services.AddScoped<ITimeEntryChargeResolver, TicketTimeChargeResolver>();
                services.AddSingleton(new Mock<IExternalTimeClock>().Object);
                configure?.Invoke(services);
            },
            async schema =>
            {
                await TimeTrackerIndexSchema.CreateAsync(schema);
                await AgreementsIndexSchema.CreateAsync(schema);
            },
            [new TimeTrackerIndexProvider(), new TimeCategoryIndexProvider(), new TimeStageIndexProvider(), new AgreementIndexProvider()],
            [TimeTrackerConstants.CollectionName, AgreementsConstants.CollectionName]);

    // The desk's stage for ticket work, which time is logged in.
    private static async Task<string> AddTicketStageAsync(IServiceProvider services)
    {
        var stages = services.GetRequiredService<TimeStageManager>();
        var stage = await stages.NewAsync();
        stage.Name = "Tickets";
        await stages.CreateAsync(stage);
        (await services.GetRequiredService<ICatalog<TicketDesk>>().GetAllAsync()).Single(desk => desk.ItemId == "support").Put(new TicketDeskTimeSettings { StageId = stage.ItemId });

        return stage.ItemId;
    }

    private static Task<bool> LogAsync(CalendarTestHarness harness, string ticketId, string stageId, double fromHour, double toHour)
        => harness.RunAsync(async services =>
        {
            var result = await services.GetRequiredService<ITimeTrackerService>().AddAsync(new TimeEntry { UserId = "ana", UserName = "Ana", StageId = stageId, StartUtc = _day.AddHours(fromHour), EndUtc = _day.AddHours(toHour), Source = TimeTrackerConstants.Sources.Ticket, SourceRef = TicketTime.SourceRefOf(ticketId) }, "ana", null);
            Assert.True(result.Succeeded, string.Join(" ", result.Errors));

            return true;
        });

    private static ContentItem Ticket(string id, string agreementId, TicketBillingType? billingType)
    {
        var item = new ContentItem
        {
            ContentItemId = id,
            ContentType = TicketsConstants.DefaultContentType,
            Latest = true,
            Published = true,
            DisplayText = id,
            CreatedUtc = _day,
            ModifiedUtc = _day,
        };
        item.Apply(new TicketPart
        {
            Number = id,
            DeskId = "support",
            StatusId = "open",
            StatusCategory = TicketStatusCategory.Open,
            PriorityId = "normal",
            AccountId = "contoso",
            AgreementId = agreementId,
            BillingType = billingType,
        });

        return item;
    }
}
