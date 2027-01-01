using System.Security.Claims;
using CrestApps.OrchardCore.Accounts.B2B;
using CrestApps.OrchardCore.Accounts.B2B.Indexes;
using CrestApps.OrchardCore.Accounts.B2B.Migrations;
using CrestApps.OrchardCore.Accounts.B2B.Reports.DataSources;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.BusinessHours.Core;
using CrestApps.OrchardCore.Learning;
using CrestApps.OrchardCore.Learning.Core.Indexes;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Reports;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.ServiceLevels;
using CrestApps.OrchardCore.ServiceLevels.Core;
using CrestApps.OrchardCore.ServiceLevels.Core.Indexes;
using CrestApps.OrchardCore.ServiceLevels.Models;
using CrestApps.OrchardCore.ServiceLevels.Reports;
using CrestApps.OrchardCore.ServiceLevels.Services;
using CrestApps.OrchardCore.Staff;
using CrestApps.OrchardCore.Staff.Reports;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Commerce.B2B;
using CrestApps.OrchardCore.Tests.Learning;
using CrestApps.OrchardCore.Tests.Modules.Accounts;
using CrestApps.OrchardCore.Tests.Modules.Reports.Designer;
using CrestApps.OrchardCore.Tests.Workforce;
using CrestApps.OrchardCore.Timeline;
using CrestApps.OrchardCore.Timeline.Core;
using CrestApps.OrchardCore.Timeline.Core.Indexes;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Reports;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.DataSources;
using OrchardCore.Settings;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Modules.Reports;

/// <summary>
/// SEC-A12: the data sets that check each record's reader themselves say their rows are the reader's own, also for a reader
/// who sees everything, so a scheduled report view never gives those rows to somebody who sees less. The data sets that only
/// leave out what is no row for anybody (a draft, an enrollment that isn't completed), or load names before the read, say
/// the opposite, so a scheduled view of theirs is read by everybody who may read the data set and not by its owner only.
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

    [Theory]
    [InlineData(CommerceReportDataSets.B2BAccountSource.B2BAccounts, 1)]
    [InlineData(CommerceReportDataSets.B2BAccountSource.B2BBuyers, 2)]
    public async Task B2BAccountsAndTheirBuyers_AreTheSameForEveryReader(string dataSet, int rows)
    {
        // Arrange: a published account with two buyers, and a draft, which is a row for nobody.
        await using var harness = await CalendarTestHarness.CreateAsync(
            services =>
            {
                services.AddLocalization();
                services.AddSingleton(Mock.Of<ISiteService>(service => service.GetSiteSettingsAsync() == Task.FromResult<ISite>(new SiteSettings())));
            },
            async schema => await new B2BAccountMigrations(new InMemoryContentDefinitionManager()) { SchemaBuilder = schema }.CreateAsync(),
            [new B2BAccountIndexProvider()]);
        await harness.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();

            await session.SaveAsync(TestB2BAccounts.CreateItem("account-1", "Contoso", members:
            [
                new AccountMember { UserId = "user-1", UserName = "ada", Role = AccountMemberRole.Admin },
                new AccountMember { UserId = "user-2", UserName = "bob", Role = AccountMemberRole.Member },
            ]));
            await session.SaveAsync(TestB2BAccounts.CreateItem("account-2", "Draft", published: false, members: [new AccountMember { UserId = "user-3", UserName = "eve", Role = AccountMemberRole.Member }]));
        });

        // Act and assert
        await AssertTheSameForEveryReaderAsync(
            harness,
            services => new B2BAccountReportDataSource([ActivatorUtilities.CreateInstance<B2BAccountsReportDataSet>(services), ActivatorUtilities.CreateInstance<B2BBuyersReportDataSet>(services)]),
            dataSet,
            B2BAccountsPermissions.ManageB2BAccounts.Name,
            rows);
    }

    [Fact]
    public async Task StaffMembers_AreTheSameForEveryReader()
    {
        // Arrange
        await using var harness = await WorkforceTests.CreateAsync(services => services.AddScoped<IStaffReportDataSet, StaffMembersReportDataSet>());
        await WorkforceTests.AddWorkerAsync(harness, "Lee Park");
        await WorkforceTests.AddWorkerAsync(harness, "Ana Lopez");

        // Act and assert
        await AssertTheSameForEveryReaderAsync(
            harness,
            services => ActivatorUtilities.CreateInstance<StaffReportDataSource>(services),
            StaffMembersReportDataSet.DataSetName,
            StaffPermissions.ViewStaff.Name,
            rows: 2);
    }

    [Theory]
    [InlineData(LearningCompletionsReportDataSet.DataSetName)]
    [InlineData(LearningCourseStaffReportDataSet.DataSetName)]
    public async Task CompletionsAndCourseStaff_AreTheSameForEveryReader(string dataSet)
    {
        // Arrange: an enrollment that is completed and one that isn't, and a published course and a draft with staff.
        var (harness, _, _) = await LearningTestHarness.CreateAsync(
            services =>
            {
                services.AddScoped<ILearningReportDataSet, LearningCompletionsReportDataSet>();
                services.AddScoped<ILearningReportDataSet, LearningCourseStaffReportDataSet>();
                services.AddScoped<LearningReportDataSource>();
            },
            LearningIndexSchema.CreateCourseStaffIndexAsync,
            [new CourseStaffIndexProvider()]);
        await using var _ = harness;
        await harness.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();

            await session.SaveAsync(new Enrollment { ItemId = "e1", UserId = "learner-1", CourseId = "course-1", Status = EnrollmentStatus.Completed }, collection: LearningConstants.CollectionName);
            await session.SaveAsync(new Enrollment { ItemId = "e2", UserId = "learner-2", CourseId = "course-1", Status = EnrollmentStatus.Active }, collection: LearningConstants.CollectionName);
            await session.SaveAsync(Course("course-1", published: true));
            await session.SaveAsync(Course("course-2", published: false));
        });

        // Act and assert
        await AssertTheSameForEveryReaderAsync(
            harness,
            services => services.GetRequiredService<LearningReportDataSource>(),
            dataSet,
            LearningPermissions.ViewLearningReports.Name,
            rows: 1);
    }

    // IDataSource has static members, so it can't be a type argument of Func.
    private delegate IDataSource CreateSource(IServiceProvider services);

    // Two readers who may read the data set get the same rows, which are then nobody's own, and a reader who may not gets
    // none. The database still never groups the rows itself: it would count the ones that are left out.
    private static async Task AssertTheSameForEveryReaderAsync(CalendarTestHarness harness, CreateSource createSource, string dataSet, string permission, int rows)
    {
        foreach (var reader in new[] { CalendarTestHarness.User("first", permission), CalendarTestHarness.User("second", permission, "role:Agent") })
        {
            var context = new DataSourceContext { User = reader };

            Assert.Equal(rows, await harness.RunAsync(services => ReadAsync(createSource(services), dataSet, context), commit: false));
            Assert.False(ReportRowScope.IsRestricted(context));
            Assert.True(ReportRowScope.IsNarrowed(context));
        }

        var outsider = new DataSourceContext { User = CalendarTestHarness.User("outsider") };

        Assert.Equal(0, await harness.RunAsync(services => ReadAsync(createSource(services), dataSet, outsider), commit: false));
        Assert.Null(await harness.RunAsync(
            async services => await ((IDataAggregateSource)createSource(services)).AggregateAsync(new DataAggregateQuery { DataSet = dataSet, Context = new DataSourceContext { User = CalendarTestHarness.User("first", permission) } }, TestContext.Current.CancellationToken),
            commit: false));
    }

    private static ContentItem Course(string id, bool published)
    {
        var item = new ContentItem
        {
            ContentItemId = id,
            ContentItemVersionId = id + "-v1",
            ContentType = LearningConstants.ContentTypes.Course,
            DisplayText = id,
            Latest = true,
            Published = published,
        };
        item.Weld(new CoursePart { Staff = [new CourseStaffMember { UserId = "teacher-1", Role = "Teacher" }] });

        return item;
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
