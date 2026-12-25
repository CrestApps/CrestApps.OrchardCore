using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Approvals.PersonalData;
using CrestApps.OrchardCore.TimeTracker.Core.Indexes;
using CrestApps.OrchardCore.TimeTracker.Core.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.TimeTracker;

/// <summary>
/// A person's time approvals in a personal data request: exported with their history, and on erasure their name goes
/// and they are scrubbed from the notes, while the period, hours and status stay for payroll and billing. A manager who
/// decided keeps their name.
/// </summary>
public sealed class TimeApprovalPersonalDataTests : IAsyncLifetime
{
    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"time-approval-pd-{Guid.NewGuid():N}.db");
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
            await session.SaveAsync(Approval("pat-week", "pat-id", "Pat Doe"), false, TimeTrackerConstants.CollectionName, cancellationToken);
            await session.SaveAsync(Approval("lee-week", "lee-id", "Lee Roe"), false, TimeTrackerConstants.CollectionName, cancellationToken);
            await session.SaveChangesAsync(cancellationToken);
        }
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _databasePath);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task Export_ListsThePersonsApprovals_AndAnonymize_RemovesTheirName_KeepingTheHours()
    {
        // Arrange
        var subject = new PersonalDataSubject(userId: "pat-id");
        subject.AddName("Pat Doe");
        var export = new PersonalDataExport();
        var result = new PersonalDataAnonymizeResult();

        // Act
        await using (var session = _store.CreateSession())
        {
            await new TimeApprovalPersonalDataContributor(new TimeApprovalStore(session)).ExportAsync(new PersonalDataExportContext(subject, export), TestContext.Current.CancellationToken);
        }

        await using (var session = _store.CreateSession())
        {
            await new TimeApprovalPersonalDataContributor(new TimeApprovalStore(session)).AnonymizeAsync(new PersonalDataAnonymizeContext(subject, "[removed]", result), TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        // Assert
        var record = Assert.Single(export.Records);
        Assert.Equal(("pat-week", "Pat Doe", "Rejected"), (record.Id, record.Fields[nameof(TimeApproval.UserName)], record.Fields["History2.Action"]));
        Assert.Equal(1, result.Records[TimeApprovalPersonalDataContributor.TimeApprovalKind]);

        await using var reader = _store.CreateSession();
        var stored = await new TimeApprovalStore(reader).FindByIdAsync("pat-week", TestContext.Current.CancellationToken);
        Assert.Equal(("[removed]", "[removed]", 2400), (stored.UserName, stored.SubmittedBy, stored.TotalMinutes));
        Assert.Equal("[removed]", stored.History[0].By);
        Assert.Equal("Morgan Manager", stored.History[1].By);
        Assert.DoesNotContain("Pat Doe", stored.DecisionNote, StringComparison.Ordinal);
        Assert.DoesNotContain("Pat Doe", stored.History[1].Note, StringComparison.Ordinal);

        var other = await new TimeApprovalStore(reader).FindByIdAsync("lee-week", TestContext.Current.CancellationToken);
        Assert.Equal("Lee Roe", other.UserName);
    }

    private static TimeApproval Approval(string id, string userId, string name)
        => new()
        {
            ItemId = id,
            UserId = userId,
            UserName = name,
            PeriodStart = new DateOnly(2026, 11, 30),
            PeriodEnd = new DateOnly(2026, 12, 6),
            TimeZoneId = "America/New_York",
            PeriodStartUtc = new DateTime(2026, 11, 30, 5, 0, 0, DateTimeKind.Utc),
            PeriodEndUtc = new DateTime(2026, 12, 7, 5, 0, 0, DateTimeKind.Utc),
            Status = TimeApprovalStatus.Rejected,
            TotalMinutes = 2400,
            SubmittedUtc = new DateTime(2026, 12, 7, 15, 0, 0, DateTimeKind.Utc),
            SubmittedBy = name,
            DecidedBy = "Morgan Manager",
            DecisionNote = $"{name}, add Friday's hours.",
            History =
            [
                new TimeApprovalChange { Utc = new DateTime(2026, 12, 7, 15, 0, 0, DateTimeKind.Utc), By = name, Action = TimeApprovalActions.Submitted },
                new TimeApprovalChange { Utc = new DateTime(2026, 12, 8, 15, 0, 0, DateTimeKind.Utc), By = "Morgan Manager", Action = TimeApprovalActions.Rejected, Note = $"{name}, add Friday's hours." },
            ],
            CreatedUtc = new DateTime(2026, 11, 30, 5, 0, 0, DateTimeKind.Utc),
        };
}
