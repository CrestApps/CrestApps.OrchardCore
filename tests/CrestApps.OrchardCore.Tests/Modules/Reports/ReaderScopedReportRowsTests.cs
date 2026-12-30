using System.Security.Claims;
using CrestApps.OrchardCore.BusinessHours.Core;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.ServiceLevels;
using CrestApps.OrchardCore.ServiceLevels.Core;
using CrestApps.OrchardCore.ServiceLevels.Core.Indexes;
using CrestApps.OrchardCore.ServiceLevels.Models;
using CrestApps.OrchardCore.ServiceLevels.Reports;
using CrestApps.OrchardCore.ServiceLevels.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Modules.Reports.Designer;
using CrestApps.OrchardCore.Timeline;
using CrestApps.OrchardCore.Timeline.Core;
using CrestApps.OrchardCore.Timeline.Core.Indexes;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Reports;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DataSources;

namespace CrestApps.OrchardCore.Tests.Modules.Reports;

/// <summary>
/// SEC-A12: the data sets that check each record's reader themselves say their rows are the reader's own, also for a reader
/// who sees everything, so a scheduled report view never gives those rows to somebody who sees less.
/// </summary>
public sealed class ReaderScopedReportRowsTests
{
    private static readonly RecordRef _order = new("Order", "o1");

    [Theory]
    [InlineData("role:Agent", 2)]
    [InlineData("role:Customer", 1)]
    public async Task TimelineEntries_AreTheReadersOwn(string claim, int rows)
    {
        // Arrange: an internal note only agents see, and a public comment.
        await using var harness = await CalendarTestHarness.CreateAsync(
            services =>
            {
                services.AddTimelineCore();
                services.AddTimelineAccessProvider<OrdersForAgents>();
            },
            TimelineIndexSchema.CreateAsync,
            [new TimelineEntryIndexProvider()],
            [TimelineConstants.CollectionName]);
        await harness.RunAsync(async services =>
        {
            var timeline = services.GetRequiredService<ITimelineService>();

            await timeline.AddAsync(new TimelineEntry { Subject = _order, Kind = TimelineConstants.Kinds.Note, Visibility = TimelineVisibility.Internal, Body = "Photo of the damage." });
            await timeline.AddAsync(new TimelineEntry { Subject = _order, Kind = TimelineConstants.Kinds.Comment, Visibility = TimelineVisibility.Public, Body = "Your invoice." });
        });
        var context = new DataSourceContext { User = CalendarTestHarness.User("reader", claim) };

        // Act
        var read = await harness.RunAsync(
            services => ReadAsync(new TimelineReportDataSource(ActivatorUtilities.CreateInstance<TimelineEntriesReportDataSet>(services)), TimelineReportDataSource.EntriesDataSet, context),
            commit: false);

        // Assert
        Assert.Equal(rows, read);
        Assert.True(ReportRowScope.IsRestricted(context));
    }

    [Theory]
    [InlineData(true, 2)]
    [InlineData(false, 1)]
    public async Task ServiceLevelTimers_AreTheReadersOwn(bool seesEveryTimer, int rows)
    {
        // Arrange: a timer on a ticket the reader may see, and one on a ticket only a manager of the policies sees.
        await using var harness = await CalendarTestHarness.CreateAsync(
            services =>
            {
                services.AddOpenHours();
                services.AddServiceLevelsCore();
                services.AddScoped<IServiceLevelTimerAccessProvider, FirstTicketOnly>();
            },
            ServiceLevelsIndexSchema.CreateAsync,
            [new ServiceLevelPolicyIndexProvider(), new ServiceLevelTimerIndexProvider()],
            [ServiceLevelsConstants.CollectionName]);
        await harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IServiceLevelPolicyManager>();
            var policy = await manager.NewAsync();

            policy.Name = "Standard";
            policy.Scope = "Tickets";
            policy.Targets = [new ServiceLevelTarget { Metric = ServiceLevelMetrics.FirstResponse, Minutes = 60 }];
            await manager.CreateAsync(policy);

            foreach (var ticket in new[] { "t1", "t2" })
            {
                await services.GetRequiredService<IServiceLevelTracker>().StartAsync(new ServiceLevelStart
                {
                    Subject = new RecordRef("Ticket", ticket),
                    Metric = ServiceLevelMetrics.FirstResponse,
                    PolicyId = policy.ItemId,
                    StartUtc = CalendarTestHarness.Now.AddMinutes(-10),
                });
            }
        });
        var context = new DataSourceContext { User = CalendarTestHarness.User("reader", seesEveryTimer ? [ServiceLevelsPermissions.ManageServiceLevelPolicies.Name] : []) };

        // Act
        var read = await harness.RunAsync(
            services => ReadAsync(new ServiceLevelReportDataSource(ActivatorUtilities.CreateInstance<ServiceLevelTimersReportDataSet>(services)), ServiceLevelReportDataSource.TimersDataSet, context),
            commit: false);

        // Assert
        Assert.Equal(rows, read);
        Assert.True(ReportRowScope.IsRestricted(context));
    }

    private static async Task<int> ReadAsync(IDataSource source, string dataSet, DataSourceContext context)
        => (await ReportDesignerTestServices.ReadAsync(source, new DataSourceQuery
        {
            DataSet = dataSet,
            Fields = new HashSet<string>(StringComparer.Ordinal),
            MaxRows = 100,
            Context = context,
        }, TestContext.Current.CancellationToken)).Rows.Count;

    private sealed class OrdersForAgents : ITimelineAccessProvider
    {
        public string SubjectKind => "Order";

        public Task<bool> CanViewAsync(ClaimsPrincipal user, RecordRef subject, TimelineVisibility visibility, CancellationToken cancellationToken = default)
            => Task.FromResult(visibility == TimelineVisibility.Public || user.IsInRole("Agent"));

        public Task<bool> CanAddAsync(ClaimsPrincipal user, RecordRef subject, string kind, TimelineVisibility visibility, CancellationToken cancellationToken = default)
            => Task.FromResult(user.IsInRole("Agent"));
    }

    private sealed class FirstTicketOnly : IServiceLevelTimerAccessProvider
    {
        public string SubjectKind => "Ticket";

        public Task<IReadOnlySet<string>> GetVisibleAsync(ClaimsPrincipal user, IReadOnlyCollection<string> subjectIds, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlySet<string>>(subjectIds.Where(id => id == "t1").ToHashSet(StringComparer.Ordinal));
    }
}
