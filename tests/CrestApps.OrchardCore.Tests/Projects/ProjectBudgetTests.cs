using CrestApps.Core;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Reports;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Modules.Reports.Designer;
using CrestApps.OrchardCore.TimeTracker.Approvals.Projects;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.DataSources;

namespace CrestApps.OrchardCore.Tests.Projects;

/// <summary>
/// Budgets, actuals, thresholds and change orders (WP09-T04): actuals are approved time at cost from Time Tracker's cost
/// source, a threshold is told once, an approved change order adds its line to the budget once, and project managers
/// approve the time logged on their projects.
/// </summary>
public sealed class ProjectBudgetTests
{
    [Fact]
    public async Task Actuals_EqualApprovedTimeAtCost()
    {
        // Arrange: approved and posted time with snapshots, an approved non-billable entry priced by the resolver, and
        // time not approved yet, which costs nothing.
        var entries = new List<TimeEntry>();
        var time = new Mock<ITimeTrackerService>();

        time.Setup(service => service.ListAsync(It.IsAny<TimeEntryQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((TimeEntryQuery query, CancellationToken _) => [.. entries.Where(entry => query.SourceRefs.Contains(entry.SourceRef))]);

        var rates = new Mock<IRateResolver>();

        rates.Setup(resolver => resolver.ResolveAsync(It.IsAny<RateRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RateResolution { CostRate = new RateAmount(48m, "USD") });

        await using var kit = await ProjectsKit.CreateAsync(services => services.AddProjectCostSource<ProjectTimeCostSource>()
            .AddSingleton(time.Object)
            .AddSingleton(Mock.Of<ITimeApprovalService>())
            .AddSingleton(rates.Object));
        var project = await kit.AddProjectAsync(project => project.BudgetLines = [new ProjectBudgetLine { Category = ProjectCostCategory.Labor, Hours = 20, Amount = 1000 }]);
        var task = (await kit.AddTaskAsync(project.ItemId, "Build", 960)).Value;

        entries.Add(Entry("e1", task.ItemId, 90, TimeEntryApprovalState.Approved, costRate: 40m));
        entries.Add(Entry("e2", task.ItemId, 30, TimeEntryApprovalState.Posted, costRate: 60m));
        entries.Add(Entry("e3", task.ItemId, 60, TimeEntryApprovalState.Approved, costRate: null));
        entries.Add(Entry("e4", task.ItemId, 120, TimeEntryApprovalState.Submitted, costRate: 40m));
        entries.Add(Entry("e5", "another-task", 60, TimeEntryApprovalState.Approved, costRate: 40m));

        // Act
        var summary = await kit.RunAsync(services => services.GetRequiredService<IProjectBudgetService>().GetSummaryAsync(project, TestContext.Current.CancellationToken));

        // Assert: 1.5 h x 40 + 0.5 h x 60 + 1 h x 48 = 138.00 over 180 minutes.
        Assert.Equal(138.00m, summary.ActualAmount);
        Assert.Equal(180, summary.ActualMinutes);
        Assert.Equal(1000m, summary.PlannedAmount);
        Assert.Equal(13.8m, summary.PercentUsed);
        Assert.Equal(["e1", "e2", "e3"], summary.Costs.Select(cost => cost.SourceId));
    }

    [Fact]
    public async Task ActualsAndForecast_RoundToTheProjectCurrency()
    {
        // Arrange: a project in yen; 30 minutes approved at a cost of 1,234.5 yen an hour, and 16 hours of work left at
        // the budget's 1,000 yen for 3 hours.
        var entries = new List<TimeEntry>();
        var time = new Mock<ITimeTrackerService>();

        time.Setup(service => service.ListAsync(It.IsAny<TimeEntryQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((TimeEntryQuery query, CancellationToken _) => [.. entries.Where(entry => query.SourceRefs.Contains(entry.SourceRef))]);

        await using var kit = await ProjectsKit.CreateAsync(services => services.AddProjectCostSource<ProjectTimeCostSource>()
            .AddSingleton(time.Object)
            .AddSingleton(Mock.Of<ITimeApprovalService>())
            .AddSingleton(Mock.Of<IRateResolver>()));
        var project = await kit.AddProjectAsync(project =>
        {
            project.Currency = "JPY";
            project.BudgetLines = [new ProjectBudgetLine { Category = ProjectCostCategory.Labor, Hours = 3, Amount = 1000 }];
        });
        var task = (await kit.AddTaskAsync(project.ItemId, "Build", 960, task => task.RemainingMinutes = 960)).Value;
        var entry = Entry("e1", task.ItemId, 30, TimeEntryApprovalState.Approved, costRate: null);
        entry.Put(new RateSnapshot { BillRate = 2000m, CostRate = 1234.5m, Currency = "JPY" });
        entries.Add(entry);

        // Act
        var summary = await kit.RunAsync(services => services.GetRequiredService<IProjectBudgetService>().GetSummaryAsync(project, TestContext.Current.CancellationToken));

        // Assert: 617.25 is 617 yen; 617 + 16 x 333.33 = 5,950.33 is 5,950 yen.
        Assert.Equal((617m, 5950m), (summary.ActualAmount, summary.ForecastAmount));
    }

    [Fact]
    public async Task BudgetsDataSet_GivesWhatTheProjectPageShows()
    {
        // Arrange: a cost in the project's currency and one in another, which is counted apart.
        var source = new Mock<IProjectCostSource>();
        source.Setup(value => value.GetCostsAsync(It.IsAny<Project>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ProjectCost { Category = ProjectCostCategory.Labor, Amount = 250, Minutes = 150, Currency = "USD" },
                new ProjectCost { Category = ProjectCostCategory.Expense, Amount = 99, Currency = "EUR" },
            ]);

        await using var kit = await ProjectsKit.CreateAsync(services => services.AddSingleton(source.Object));
        var project = await kit.AddProjectAsync(project => project.BudgetLines = [new ProjectBudgetLine { Category = ProjectCostCategory.Labor, Hours = 10, Amount = 1000 }]);
        await kit.AddTaskAsync(project.ItemId, "Build", 480, task => task.RemainingMinutes = 480);

        // Act
        var summary = await kit.RunAsync(services => services.GetRequiredService<IProjectBudgetService>().GetSummaryAsync(project, TestContext.Current.CancellationToken));
        var allowed = await ReadBudgetsAsync(kit, ProjectsPermissions.ViewAllProjects, ProjectsPermissions.ViewProjectFinancials);
        var refused = await ReadBudgetsAsync(kit, ProjectsPermissions.ViewAllProjects);

        // Assert: 250 so far, and the 8 hours left at 100 an hour.
        Assert.Equal((250m, 1050m, 1), (summary.ActualAmount, summary.ForecastAmount, summary.ForeignCurrencyCosts));
        var row = Assert.Single(allowed.Rows);
        object Value(string field) => row[allowed.Fields.Select((candidate, index) => (candidate.Name, index)).Single(candidate => candidate.Name == field).index];
        Assert.Equal(project.ItemId, Value("ProjectId"));
        Assert.Equal((summary.PlannedAmount, summary.ActualAmount, summary.ForecastAmount, summary.PercentUsed.Value), (Convert.ToDecimal(Value("PlannedAmount")), Convert.ToDecimal(Value("ActualAmount")), Convert.ToDecimal(Value("ForecastAmount")), Convert.ToDecimal(Value("PercentUsed"))));
        Assert.Equal(1L, Convert.ToInt64(Value("ForeignCurrencyCosts")));
        Assert.Empty(refused.Rows);
    }

    [Fact]
    public async Task Threshold_ToldOnceWhenReached()
    {
        // Arrange
        var actual = 0m;
        var source = new Mock<IProjectCostSource>();

        source.Setup(value => value.GetCostsAsync(It.IsAny<Project>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => [new ProjectCost { Category = ProjectCostCategory.Labor, Amount = actual, Minutes = 60, Currency = "USD" }]);

        await using var kit = await ProjectsKit.CreateAsync(services => services.AddSingleton(source.Object));
        var project = await kit.AddProjectAsync(project => project.BudgetLines = [new ProjectBudgetLine { Category = ProjectCostCategory.Labor, Amount = 1000 }]);

        // Act
        actual = 500;
        var none = await kit.RunAsync(services => services.GetRequiredService<IProjectBudgetService>().CheckThresholdsAsync(project.ItemId, TestContext.Current.CancellationToken));
        actual = 850;
        var first = await kit.RunAsync(services => services.GetRequiredService<IProjectBudgetService>().CheckThresholdsAsync(project.ItemId, TestContext.Current.CancellationToken));
        var again = await kit.RunAsync(services => services.GetRequiredService<IProjectBudgetService>().CheckThresholdsAsync(project.ItemId, TestContext.Current.CancellationToken));
        actual = 1200;
        var over = await kit.RunAsync(services => services.GetRequiredService<IProjectBudgetService>().CheckThresholdsAsync(project.ItemId, TestContext.Current.CancellationToken));

        // Assert
        Assert.Empty(none);
        Assert.Equal([80], first);
        Assert.Empty(again);
        Assert.Equal([100], over);
        Assert.Equal(["threshold:80", "threshold:100"], kit.Observer.Events.Where(text => text.StartsWith("threshold:", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task ChangeOrder_UpdatesBudget()
    {
        // Arrange
        await using var kit = await ProjectsKit.CreateAsync();
        var project = await kit.AddProjectAsync(project => project.BudgetLines = [new ProjectBudgetLine { Category = ProjectCostCategory.Labor, Hours = 10, Amount = 900 }]);
        var created = await kit.RunAsync(async services =>
        {
            var changeOrder = await services.GetRequiredService<CrestApps.Core.Services.ICatalogManager<ChangeOrder>>().NewAsync();

            changeOrder.ProjectId = project.ItemId;
            changeOrder.Title = "Two more sites";
            changeOrder.Category = ProjectCostCategory.Labor;
            changeOrder.EffortDeltaMinutes = 480;
            changeOrder.AmountDelta = 720;

            return await services.GetRequiredService<IChangeOrderService>().CreateAsync(changeOrder, TestContext.Current.CancellationToken);
        });

        // Act
        var draftApproval = await kit.RunAsync(services => services.GetRequiredService<IChangeOrderService>().ApproveAsync(created.Value.ItemId, null, "sponsor", null, TestContext.Current.CancellationToken));
        var submitted = await kit.RunAsync(services => services.GetRequiredService<IChangeOrderService>().SubmitAsync(created.Value.ItemId, null, TestContext.Current.CancellationToken));
        var approved = await kit.RunAsync(services => services.GetRequiredService<IChangeOrderService>().ApproveAsync(created.Value.ItemId, null, "sponsor", "Agreed on the call.", TestContext.Current.CancellationToken));
        var twice = await kit.RunAsync(services => services.GetRequiredService<IChangeOrderService>().ApproveAsync(created.Value.ItemId, null, "sponsor", null, TestContext.Current.CancellationToken));
        var stored = await kit.RunAsync(services => services.GetRequiredService<IProjectService>().FindAsync(project.ItemId, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal("CO-00001", created.Value.Number);
        Assert.False(draftApproval.Succeeded);
        Assert.Equal(ChangeOrderStatus.Submitted, submitted.Value.Status);
        Assert.Equal((ChangeOrderStatus.Applied, "sponsor", "Agreed on the call."), (approved.Value.Status, approved.Value.DecidedBy, approved.Value.DecisionNote));
        Assert.True(twice.Succeeded);
        Assert.Equal(2, stored.BudgetLines.Count);
        Assert.Equal((8m, 720m, created.Value.ItemId), (stored.BudgetLines[1].Hours, stored.BudgetLines[1].Amount, stored.BudgetLines[1].ChangeOrderId));
        Assert.Equal(1620m, stored.BudgetLines.Sum(line => line.Amount));
    }

    [Fact]
    public async Task ProjectManager_ApprovesTimeOnTheirProjects()
    {
        // Arrange
        await using var kit = await ProjectsKit.CreateAsync();
        var mine = await kit.AddProjectAsync(project => project.ManagerUserId = "pm-ann");
        var theirs = await kit.AddProjectAsync(project => project.ManagerUserId = "pm-bob");
        var own = await kit.AddProjectAsync(project => project.ManagerUserId = "tech-tom");
        var a = (await kit.AddTaskAsync(mine.ItemId, "A", 480)).Value;
        var b = (await kit.AddTaskAsync(theirs.ItemId, "B", 480)).Value;
        var c = (await kit.AddTaskAsync(own.ItemId, "C", 480)).Value;

        // Act
        var approvers = await kit.RunAsync(services => new CrestApps.OrchardCore.Projects.TimeTracking.ProjectManagerApproverSource(
            services.GetRequiredService<CrestApps.OrchardCore.Projects.Core.Services.ProjectTaskStore>(),
            services.GetRequiredService<CrestApps.OrchardCore.Projects.Core.Services.ProjectStore>())
            .GetApproverUserIdsAsync(new TimeApproval { UserId = "tech-tom" }, [Entry("e1", a.ItemId, 60, TimeEntryApprovalState.Submitted, null), Entry("e2", b.ItemId, 60, TimeEntryApprovalState.Submitted, null), Entry("e3", c.ItemId, 60, TimeEntryApprovalState.Submitted, null), new TimeEntry { ItemId = "ticket", Source = "Ticket", SourceRef = "Ticket:t-1" }], TestContext.Current.CancellationToken));

        // Assert: the managers of the two other projects; the person never approves their own time.
        Assert.Equal(["pm-ann", "pm-bob"], approvers.Order(StringComparer.Ordinal));
    }

    private static Task<DataRowSet> ReadBudgetsAsync(ProjectsKit kit, params global::OrchardCore.Security.Permissions.Permission[] permissions)
        => kit.RunAsync(services =>
        {
            var dataSet = new ProjectBudgetsDataSet(
                services.GetRequiredService<global::YesSql.ISession>(),
                services.GetRequiredService<IAuthorizationService>(),
                services.GetRequiredService<IProjectAccessService>(),
                services.GetRequiredService<IProjectBudgetService>(),
                RecipeRoundTrip.Localizer<ProjectBudgetsDataSet>());

            return ReportDesignerTestServices.ReadAsync(new ProjectsReportDataSource([dataSet]), new DataSourceQuery
            {
                DataSet = ProjectBudgetsDataSet.DataSetName,
                Fields = new HashSet<string>(StringComparer.Ordinal),
                MaxRows = 100,
                Context = new DataSourceContext { User = ProjectsKit.User("finance", permissions) },
            }, TestContext.Current.CancellationToken);
        });

    private static TimeEntry Entry(string id, string taskId, int minutes, TimeEntryApprovalState state, decimal? costRate)
    {
        var start = new DateTime(2026, 12, 7, 14, 0, 0, DateTimeKind.Utc);
        var entry = new TimeEntry
        {
            ItemId = id,
            UserId = "tech-tom",
            Source = ProjectsConstants.TimeSource,
            SourceRef = ProjectTime.SourceRefOf(taskId),
            StartUtc = start,
            EndUtc = start.AddMinutes(minutes),
            ApprovalState = state,
        };

        if (costRate is { } cost)
        {
            entry.Put(new RateSnapshot { BillRate = 150m, CostRate = cost, Currency = "USD" });
        }

        return entry;
    }
}
