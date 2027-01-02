using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Modules.Reports.Designer;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Approvals.Reports;
using CrestApps.OrchardCore.TimeTracker.Approvals.Services;
using CrestApps.OrchardCore.TimeTracker.Core.Indexes;
using CrestApps.OrchardCore.TimeTracker.Models;
using Moq;
using OrchardCore.DataSources;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.TimeTracker;

/// <summary>
/// One due-day rule for a period's time: due the day after the period's last day, in the person's time zone, as the
/// time approval compliance KPI states. The compliance data set's Due and Submitted late columns follow it, and the professional services
/// KPI reads its due day from that data set.
/// </summary>
public sealed class TimeApprovalDueDateTests : IAsyncLifetime
{
    private const string Zone = "America/New_York";

    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"time-approvals-{Guid.NewGuid():N}.db");
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_databasePath};Pooling=False"));
        _store.RegisterIndexes([new TimeApprovalIndexProvider()], TimeTrackerConstants.CollectionName);

        await _store.InitializeAsync(cancellationToken);
        await _store.InitializeCollectionAsync(TimeTrackerConstants.CollectionName, cancellationToken);

        await using (var session = _store.CreateSession())
        {
            var transaction = await session.BeginTransactionAsync(cancellationToken);
            await TimeApprovalIndexSchema.CreateAsync(new SchemaBuilder(_store.Configuration, transaction));
            await transaction.CommitAsync(cancellationToken);
        }

        await using (var session = _store.CreateSession())
        {
            // The week of 30 November to 6 December 2026, in New York (UTC-5).
            await session.SaveAsync(Approval("on-monday", new DateTime(2026, 12, 7, 15, 0, 0, DateTimeKind.Utc)), false, TimeTrackerConstants.CollectionName, cancellationToken);
            await session.SaveAsync(Approval("monday-night", new DateTime(2026, 12, 8, 4, 30, 0, DateTimeKind.Utc)), false, TimeTrackerConstants.CollectionName, cancellationToken);
            await session.SaveAsync(Approval("on-tuesday", new DateTime(2026, 12, 8, 15, 0, 0, DateTimeKind.Utc)), false, TimeTrackerConstants.CollectionName, cancellationToken);
            await session.SaveAsync(Approval("on-sunday", new DateTime(2026, 12, 6, 20, 0, 0, DateTimeKind.Utc)), false, TimeTrackerConstants.CollectionName, cancellationToken);
            await session.SaveAsync(Approval("not-submitted", null), false, TimeTrackerConstants.CollectionName, cancellationToken);
            await session.SaveChangesAsync(cancellationToken);
        }
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _databasePath);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task ComplianceDataSet_DueTheDayAfterTheLastDay_LateOnlyAfterThatDayInThePersonsZone()
    {
        // Arrange
        await using var session = _store.CreateSession();
        var authorization = TestSecurity.Granting(TimeTrackerPermissions.TrackOwnTime, TimeTrackerPermissions.ViewTimeEntries);
        var dataSet = new TimeApprovalComplianceDataSet(
            session,
            authorization,
            new TimeApprovalAccessService(authorization, Mock.Of<IStaffMemberManager>(), Mock.Of<IStaffHierarchy>()),
            RecipeRoundTrip.Localizer<TimeApprovalComplianceDataSet>());
        var query = new DataSourceQuery
        {
            DataSet = TimeApprovalComplianceDataSet.DataSetName,
            Fields = new HashSet<string>([TimeApprovalComplianceDataSet.ApprovalIdField, "DueDate", "SubmittedLate"], StringComparer.Ordinal),
            MaxRows = 100,
            Context = new DataSourceContext { User = TestSecurity.User("manager") },
        };

        // Act
        var table = await ReportDesignerTestServices.ReadAsync(new TimeApprovalReportDataSource([dataSet]), query, TestContext.Current.CancellationToken);

        // Assert
        var fields = table.Fields.Select(field => field.Name).ToList();
        var ids = fields.IndexOf(TimeApprovalComplianceDataSet.ApprovalIdField);
        var due = fields.IndexOf("DueDate");
        var late = fields.IndexOf("SubmittedLate");

        Assert.True(due >= 0, "The compliance data set has no due day.");

        var rows = table.Rows.ToDictionary(row => (string)row[ids], StringComparer.Ordinal);

        Assert.Equal(5, rows.Count);
        Assert.All(rows.Values, row => Assert.Equal(new DateOnly(2026, 12, 7), DateOnly.FromDateTime(Convert.ToDateTime(row[due], System.Globalization.CultureInfo.InvariantCulture))));
        Assert.Equal(false, rows["on-sunday"][late]);
        Assert.Equal(false, rows["on-monday"][late]);
        Assert.Equal(false, rows["monday-night"][late]);
        Assert.Equal(true, rows["on-tuesday"][late]);
        Assert.Equal(false, rows["not-submitted"][late]);
    }

    private static TimeApproval Approval(string id, DateTime? submittedUtc)
        => new()
        {
            ItemId = id,
            UserId = id + "-user",
            UserName = id,
            PeriodStart = new DateOnly(2026, 11, 30),
            PeriodEnd = new DateOnly(2026, 12, 6),
            TimeZoneId = Zone,
            PeriodStartUtc = new DateTime(2026, 11, 30, 5, 0, 0, DateTimeKind.Utc),
            PeriodEndUtc = new DateTime(2026, 12, 7, 5, 0, 0, DateTimeKind.Utc),
            Status = submittedUtc is null ? TimeApprovalStatus.Open : TimeApprovalStatus.Submitted,
            SubmittedUtc = submittedUtc,
            CreatedUtc = new DateTime(2026, 11, 30, 5, 0, 0, DateTimeKind.Utc),
        };
}
