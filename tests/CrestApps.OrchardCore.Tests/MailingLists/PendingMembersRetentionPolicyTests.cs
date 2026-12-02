using CrestApps.OrchardCore.MailingLists;
using CrestApps.OrchardCore.MailingLists.Core;
using CrestApps.OrchardCore.MailingLists.Core.Indexes;
using CrestApps.OrchardCore.MailingLists.Core.Services;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.Tests.Utilities;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Modules;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.MailingLists;

/// <summary>
/// On a real SQLite store: the retention of unconfirmed sign-ups never deletes the record that an address left a list.
/// </summary>
public sealed class PendingMembersRetentionPolicyTests : IAsyncLifetime
{
    private static readonly DateTime _now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime _leftUtc = new(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime _signedUpUtc = new(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"mailing-lists-retention-{Guid.NewGuid():N}.db");
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_databasePath};Pooling=False"));
        _store.RegisterIndexes([new MailingListMemberIndexProvider()], MailingListsConstants.CollectionName);

        await _store.InitializeAsync(cancellationToken);
        await _store.InitializeCollectionAsync(MailingListsConstants.CollectionName, cancellationToken);

        await using (var session = _store.CreateSession())
        {
            var transaction = await session.BeginTransactionAsync(cancellationToken);
            await MailingListsIndexSchema.CreateAsync(new SchemaBuilder(_store.Configuration, transaction));
            await transaction.CommitAsync(cancellationToken);
        }

        await using (var session = _store.CreateSession())
        {
            var members = Store(session);

            // A new address that never confirmed, and one that left and then never confirmed its new sign-up.
            await members.CreateAsync(Pending("new1", "new@example.com", unsubscribedUtc: null), cancellationToken);
            await members.CreateAsync(Pending("left1", "left@example.com", _leftUtc), cancellationToken);
            await members.SaveChangesAsync(cancellationToken);
        }
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _databasePath);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task PurgeBatchAsync_DeletesANewAddressThatNeverConfirmed_AndUnsubscribesAgainOneThatLeftBefore()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;

        await using (var session = _store.CreateSession())
        {
            var policy = new PendingMembersRetentionPolicy(session, Options.Create(new MailingListsOptions()));

            Assert.True(policy.TryGetCutoff(_now, out var cutoffUtc));

            // Act
            var purged = await policy.PurgeBatchAsync(cutoffUtc, 100, cancellationToken);
            await session.SaveChangesAsync(cancellationToken);

            Assert.Equal(2, purged);
        }

        // Assert
        await using var check = _store.CreateSession();
        var members = Store(check);

        Assert.Null(await members.FindByIdAsync("new1", cancellationToken));

        var left = await members.FindByIdAsync("left1", cancellationToken);

        Assert.NotNull(left);
        Assert.Equal(MailingListMemberStatus.Unsubscribed, left.Status);
        Assert.Equal(_leftUtc, left.UnsubscribedUtc);
        Assert.Equal(_signedUpUtc, left.StatusChangedUtc);
        Assert.Null(left.VerificationNonce);

        // The next batch finds nothing left to purge.
        await using var again = _store.CreateSession();
        var next = new PendingMembersRetentionPolicy(again, Options.Create(new MailingListsOptions()));

        Assert.True(next.TryGetCutoff(_now, out var nextCutoffUtc));
        Assert.Equal(0, await next.PurgeBatchAsync(nextCutoffUtc, 100, cancellationToken));
    }

    private static MailingListMember Pending(string id, string email, DateTime? unsubscribedUtc)
        => new()
        {
            ItemId = id,
            ListId = "list1",
            NormalizedEmail = email,
            Status = MailingListMemberStatus.Pending,
            StatusChangedUtc = _signedUpUtc,
            UnsubscribedUtc = unsubscribedUtc,
            VerificationNonce = "nonce",
        };

    private static MailingListMemberStore Store(ISession session)
        => new(session, Mock.Of<IClock>(clock => clock.UtcNow == _now));
}
