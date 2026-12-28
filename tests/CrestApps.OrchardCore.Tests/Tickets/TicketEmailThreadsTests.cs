using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Email.Indexes;
using CrestApps.OrchardCore.Tickets.Email.Migrations;
using CrestApps.OrchardCore.Tickets.Email.Services;
using Moq;
using OrchardCore.Modules;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Tickets;

/// <summary>
/// The e-mails of tickets' threads on a real SQLite store: a sender chooses the <c>Message-ID</c> of their e-mail, so one
/// that copies the id of an e-mail the site sent must not take that e-mail's replies to another ticket.
/// </summary>
public sealed class TicketEmailThreadsTests : IAsyncLifetime
{
    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"ticket-email-threads-{Guid.NewGuid():N}.db");
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_databasePath};Pooling=False"));
        _store.RegisterIndexes([new TicketEmailThreadIndexProvider(), new TicketEmailMessageIndexProvider()], TicketsConstants.CollectionName);
        await _store.InitializeAsync(cancellationToken);
        await _store.InitializeCollectionAsync(TicketsConstants.CollectionName, cancellationToken);

        await using var session = _store.CreateSession();
        var transaction = await session.BeginTransactionAsync(cancellationToken);

        await new TicketEmailMigrations { SchemaBuilder = new SchemaBuilder(_store.Configuration, transaction) }.CreateAsync();
        await transaction.CommitAsync(cancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _databasePath);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task FindMessagesAsync_ReturnsTheEmailTheSiteSentFirst_ThenThoseThatCopiedItsId()
    {
        // Arrange: a stranger's e-mail that reuses the id of the site's own was recorded before it.
        await RecordAsync("ticket-stranger", "shared@contoso.com", outbound: false);
        await RecordAsync("ticket-ann", "shared@contoso.com", outbound: true);
        await RecordAsync("ticket-ann", "CAF1@mail.example.com", outbound: false);

        // Act
        await using var session = _store.CreateSession();
        var found = await Threads(session)
            .FindMessagesAsync(["<CAF1@mail.example.com>", null, "<shared@contoso.com>", "unknown@mail.example.com"], TestContext.Current.CancellationToken)
            .ToListAsync(TestContext.Current.CancellationToken);

        // Assert: in the order of the ids, whatever was recorded first.
        Assert.Equal(["ticket-ann", "ticket-ann", "ticket-stranger"], found.Select(message => message.TicketId));
        Assert.Equal([false, true, false], found.Select(message => message.IsOutbound));
    }

    private async Task RecordAsync(string ticketId, string messageId, bool outbound)
    {
        await using var session = _store.CreateSession();
        await Threads(session).RecordAsync(ticketId, "address-support", messageId, "Laptop", outbound, TestContext.Current.CancellationToken);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private static TicketEmailThreads Threads(ISession session)
    {
        var clock = new Mock<IClock>();
        clock.SetupGet(value => value.UtcNow).Returns(new DateTime(2026, 11, 16, 17, 0, 0, DateTimeKind.Utc));

        return new TicketEmailThreads(session, clock.Object);
    }
}
