using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Invoicing.Core.Indexes;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Migrations;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Core.Indexes;
using CrestApps.OrchardCore.TimeTracker.Core.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.TimeTracker;

/// <summary>
/// Time Tracker, time approval and posting on a real SQLite store, with Approvals, Staff, Rates and the agreements'
/// cover as doubles: the period of Ana (staff member <c>staff-ana</c>, New York) is submitted, approved and posted by the
/// module's own services; billable items are kept by Invoicing's own store.
/// </summary>
internal sealed class TimeApprovalKit : IAsyncDisposable
{
    public const string UserId = "ana";

    public const string StaffMemberId = "staff-ana";

    private int _requests;

    public CalendarTestHarness Harness { get; private set; }

    /// <summary>
    /// Gets or sets now; entries can't be added after it.
    /// </summary>
    public DateTime Now { get; set; } = new(2026, 12, 20, 17, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Gets or sets the bill rate the resolver answers.
    /// </summary>
    public decimal Rate { get; set; } = 150m;

    /// <summary>
    /// Gets or sets the currency of the rates.
    /// </summary>
    public string Currency { get; set; } = "USD";

    /// <summary>
    /// Gets the rates of the entries priced apart, by the entry's start.
    /// </summary>
    public Dictionary<DateTime, decimal> RatesByStart { get; } = [];

    /// <summary>
    /// Gets the cover of each agreement, by id: its kind, the balance left for the period's entries and its rounding.
    /// </summary>
    public Dictionary<string, (TimeCoverageKind Kind, int Balance, int Rounding)> Agreements { get; } = new(StringComparer.Ordinal);

    public TimeStage Billable { get; private set; }

    public TimeStage Internal { get; private set; }

    public static async Task<TimeApprovalKit> CreateAsync(string timeZoneId = "America/New_York", Action<IServiceCollection> configure = null)
    {
        var kit = new TimeApprovalKit();
        var clock = new Mock<IClock>();
        var staff = new Mock<IStaffMemberManager>();
        var timeZones = new Mock<IStaffTimeZoneResolver>();
        var hierarchy = new Mock<IStaffHierarchy>();
        var approvals = new Mock<IApprovalService>();
        var requests = new Mock<IApprovalRequestManager>();
        var rates = new Mock<IRateResolver>();
        var ana = new StaffMember { ItemId = StaffMemberId, UserId = UserId, DisplayName = "Ana", TimeZoneId = timeZoneId };

        clock.SetupGet(c => c.UtcNow).Returns(() => kit.Now);
        staff.Setup(s => s.FindByUserIdAsync(UserId, It.IsAny<CancellationToken>())).ReturnsAsync(ana);
        staff.Setup(s => s.FindByIdAsync(StaffMemberId, It.IsAny<CancellationToken>())).ReturnsAsync(ana);
        timeZones.Setup(t => t.GetTimeZoneIdAsync(It.IsAny<StaffMember>(), It.IsAny<CancellationToken>())).ReturnsAsync(timeZoneId);
        hierarchy.Setup(h => h.GetReportsAsync(It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        approvals.Setup(a => a.RequestAsync(It.IsAny<ApprovalSubmission>(), It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ApprovalSubmission submission, ClaimsPrincipal _, CancellationToken _) => new ApprovalResult
            {
                Request = new ApprovalRequest { ItemId = "req" + Interlocked.Increment(ref kit._requests), SubjectKind = submission.SubjectKind, SubjectId = submission.SubjectId, Status = ApprovalStatus.Pending },
            });
        approvals.Setup(a => a.CancelAsync(It.IsAny<ApprovalRequest>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        requests.Setup(r => r.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) => new ApprovalRequest { ItemId = id, Status = ApprovalStatus.Pending });
        rates.Setup(r => r.ResolveAsync(It.IsAny<RateRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((RateRequest request, CancellationToken _) => new RateResolution
            {
                BillRate = new RateAmount(request.WorkStartUtc is { } start && kit.RatesByStart.TryGetValue(start, out var rate) ? rate : kit.Rate, kit.Currency),
                SourceKind = RatesConstants.SourceKinds.RateCard,
                SourceCardId = "card-standard",
            });

        kit.Harness = await CalendarTestHarness.CreateAsync(
            services =>
            {
                services.AddTimeTrackerCore();
                new CrestApps.OrchardCore.TimeTracker.Approvals.Startup().ConfigureServices(services);
                services.AddSingleton(clock.Object);
                services.AddSingleton(staff.Object);
                services.AddSingleton(timeZones.Object);
                services.AddSingleton(hierarchy.Object);
                services.AddSingleton(approvals.Object);
                services.AddSingleton(requests.Object);
                services.AddSingleton(rates.Object);
                services.AddSingleton<ITimeChargeCoverageProvider>(new FixtureCoverage(kit));
                services.AddSingleton<ITimeEntryPartyResolver>(new FixtureParty());
                services.TryAddScoped<IBillableItemStore, BillableItemStore>();
                services.TryAddScoped<IBillableItemManager, BillableItemManager>();
                services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<BillableItem>, BillableItemHandler>());
                configure?.Invoke(services);
            },
            async schemaBuilder =>
            {
                await TimeTrackerIndexSchema.CreateAsync(schemaBuilder);
                await TimeApprovalIndexSchema.CreateAsync(schemaBuilder);
                await new BillableItemMigrations { SchemaBuilder = schemaBuilder }.CreateAsync();
            },
            [new TimeTrackerIndexProvider(), new TimeCategoryIndexProvider(), new TimeStageIndexProvider(), new TimeApprovalIndexProvider(), new BillableItemIndexProvider()],
            [TimeTrackerConstants.CollectionName, CrestApps.OrchardCore.Invoicing.InvoicingConstants.CollectionName]);

        var billable = await kit.Harness.RunAsync(async services =>
        {
            var categories = services.GetRequiredService<TimeCategoryManager>();
            var category = await categories.NewAsync();

            category.Name = "Billable";
            category.Code = "BILLABLE";
            await categories.CreateAsync(category);

            return category;
        });

        kit.Billable = await kit.StageAsync("Remote support", billable);
        kit.Internal = await kit.StageAsync("Internal");

        return kit;
    }

    public Task<TimeStage> StageAsync(string name, TimeCategory category = null)
        => Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<TimeStageManager>();
            var stage = await manager.NewAsync();

            stage.Name = name;
            stage.CategoryIds = category is null ? [] : [category.ItemId];
            await manager.CreateAsync(stage);

            return stage;
        });

    /// <summary>
    /// Adds an ended entry of Ana's, as a manager would.
    /// </summary>
    public Task<TimeTrackerResult> AddAsync(string id, DateTime startUtc, int minutes, bool billable = true, string chargedTo = null, string source = null)
        => Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().AddAsync(new TimeEntry
        {
            ItemId = id,
            UserId = UserId,
            UserName = "Ana",
            StageId = billable ? Billable.ItemId : Internal.ItemId,
            StartUtc = startUtc,
            EndUtc = startUtc.AddMinutes(minutes),
            Source = source?.StartsWith("WorkOrder:", StringComparison.Ordinal) == true
                ? TimeTrackerConstants.Sources.WorkOrder
                : source?.StartsWith("Ticket:", StringComparison.Ordinal) == true ? TimeTrackerConstants.Sources.Ticket : TimeTrackerConstants.Sources.Manager,
            SourceRef = source,
            ChargedTo = string.IsNullOrEmpty(chargedTo) ? default : new RecordRef("Agreement", chargedTo),
        }, "manager", "Logged after the fact."));

    public Task<TimeApprovalResult> SubmitAsync(DateOnly date)
        => Harness.RunAsync(services => services.GetRequiredService<ITimeApprovalService>().SubmitAsync(UserId, date, CalendarTestHarness.User(UserId, TimeTrackerPermissions.SubmitTime.Name)));

    public Task<TimeApprovalResult> ApproveAsync(string approvalId)
        => Harness.RunAsync(services => services.GetRequiredService<ITimeApprovalService>().ApproveAsync(approvalId, "manager", null));

    public Task<TimeApprovalResult> RecallAsync(string approvalId)
        => Harness.RunAsync(services => services.GetRequiredService<ITimeApprovalService>().RecallAsync(approvalId, "manager", "Correction."));

    public Task<TimeApproval> FindAsync(DateOnly periodStart)
        => Harness.RunAsync(services => services.GetRequiredService<ITimeApprovalService>().FindAsync(UserId, periodStart), commit: false);

    public Task<TimeEntry> EntryAsync(string id)
        => Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().FindAsync(id), commit: false);

    public Task<IReadOnlyList<TimeEntry>> EntriesAsync()
        => Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().ListAsync(new TimeEntryQuery { UserIds = [UserId] }), commit: false);

    public async Task<IReadOnlyList<BillableItem>> ItemsAsync()
        => [.. (await Harness.RunAsync(async services => await services.GetRequiredService<IBillableItemManager>().GetAllAsync(), commit: false))
            .Where(item => item.SourceType == TimeTrackerConstants.EntryRecordKind)];

    public ValueTask DisposeAsync()
        => Harness.DisposeAsync();

    // The agreements' cover from the kit's balances, split by the posting rules (fixture interpretation 9).
    private sealed class FixtureCoverage : ITimeChargeCoverageProvider
    {
        private readonly TimeApprovalKit _kit;

        public FixtureCoverage(TimeApprovalKit kit)
        {
            _kit = kit;
        }

        public string RecordKind => "Agreement";

        public Task<TimeChargeCoverage> GetCoverageAsync(RecordRef chargedTo, IReadOnlyList<TimeEntry> entries, CancellationToken cancellationToken = default)
        {
            if (!_kit.Agreements.TryGetValue(chargedTo.Id, out var agreement))
            {
                return Task.FromResult<TimeChargeCoverage>(null);
            }

            var posting = entries.Select(entry => new TimePostingEntry(entry.ItemId, entry.StartUtc, (int)Math.Round((entry.EndUtc.Value - entry.StartUtc).TotalMinutes), true, chargedTo.ToString(), false, 0m));

            return Task.FromResult(new TimeChargeCoverage
            {
                Kind = agreement.Kind,
                RoundingMinutes = agreement.Rounding,
                CoveredMinutes = agreement.Kind == TimeCoverageKind.Hours ? TimeEntryPostingCalculator.SplitBalance(posting, agreement.Balance, agreement.Rounding) : new Dictionary<string, int>(),
                Party = new RecordRef("Account", "acc-1"),
                PartyName = "Contoso",
            });
        }
    }

    private sealed class FixtureParty : ITimeEntryPartyResolver
    {
        public Task<RecordRef> ResolveAsync(TimeEntry entry, CancellationToken cancellationToken = default)
            => Task.FromResult(new RecordRef("Account", "acc-1"));
    }
}
